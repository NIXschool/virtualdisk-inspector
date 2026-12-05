using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace VirtualDiskInspector.Core.Crypto;

/// <summary>Raised when an unlock attempt is refused because of earlier failures.</summary>
public sealed class UnlockThrottledException(TimeSpan remaining) : Exception($"Locked for {remaining.TotalSeconds:0} s")
{
    public TimeSpan Remaining { get; } = remaining;
}

/// <summary>Raised when the passphrase/key file is wrong; <see cref="Delay"/> is the wait before the next attempt.</summary>
public sealed class WrongKeyException(TimeSpan delay, int failures) : Exception("Wrong passphrase or key")
{
    public TimeSpan Delay { get; } = delay;

    public int Failures { get; } = failures;
}

/// <summary>
/// Brute-force brake: after each failed unlock the next attempt for that volume is delayed exponentially
/// (3 s, 6 s, 12 s … max. 5 min). State is persisted per volume (hashed id), so restarting the program
/// does not reset it. Shared by GUI and CLI.
/// </summary>
public static class UnlockGuard
{
    private const double BaseSeconds = 3;
    private const double MaxSeconds = 300;
    private static readonly object Sync = new();

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VirtualDiskInspector", "unlock-guard.json");

    private sealed class Entry
    {
        public int Failures { get; set; }

        public DateTime LastFailureUtc { get; set; }
    }

    /// <summary>Stable, non-reversible key for a volume (image path + volume identity).</summary>
    public static string KeyFor(string imagePath, string volumeIdentity) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(imagePath).ToLowerInvariant() + "|" + volumeIdentity)))[..32];

    public static TimeSpan DelayAfter(int failures) =>
        failures <= 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(Math.Min(MaxSeconds, BaseSeconds * Math.Pow(2, failures - 1)));

    /// <summary>Remaining lockout for the volume (zero if an attempt is allowed now).</summary>
    public static TimeSpan Remaining(string key)
    {
        lock (Sync)
        {
            var map = Load();
            if (!map.TryGetValue(key, out var e))
            {
                return TimeSpan.Zero;
            }

            var left = e.LastFailureUtc + DelayAfter(e.Failures) - DateTime.UtcNow;
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }

    /// <summary>Records a failure and returns the delay until the next attempt.</summary>
    public static (TimeSpan Delay, int Failures) RegisterFailure(string key)
    {
        lock (Sync)
        {
            var map = Load();
            if (!map.TryGetValue(key, out var e))
            {
                e = new Entry();
                map[key] = e;
            }

            e.Failures++;
            e.LastFailureUtc = DateTime.UtcNow;
            Save(map);
            return (DelayAfter(e.Failures), e.Failures);
        }
    }

    public static void RegisterSuccess(string key)
    {
        lock (Sync)
        {
            var map = Load();
            if (map.Remove(key))
            {
                Save(map);
            }
        }
    }

    private static Dictionary<string, Entry> Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var map = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(FilePath)) ?? [];
                // Forget entries whose lockout expired more than a day ago.
                foreach (var k in map.Where(kv => kv.Value.LastFailureUtc < DateTime.UtcNow.AddDays(-1)).Select(kv => kv.Key).ToList())
                {
                    map.Remove(k);
                }

                return map;
            }
        }
        catch
        {
            // a corrupt file must not block unlocking forever
        }

        return [];
    }

    private static void Save(Dictionary<string, Entry> map)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(map));
        }
        catch
        {
            // best effort
        }
    }
}
