using System.Collections.Concurrent;
using System.Reflection;
using DiscUtils;

namespace VirtualDiskInspector.Core;

/// <summary>
/// Reads symbolic link targets without following them. DiscUtils resolves links in its public API (and in
/// <c>VfsFileSystem.GetDirectoryEntry</c>, even for the last path component); the raw entry is only reachable through the
/// internal VFS layer: <c>IVfsDirectory.GetEntryByName</c>, <c>VfsDirEntry.IsSymlink</c>, <c>IVfsSymlink.TargetPath</c>.
/// Accessed via reflection; any failure means "not a link", so behaviour degrades to plain DiscUtils.
/// </summary>
internal static class SymlinkReader
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private sealed record Accessor(
        PropertyInfo RootDirectory,
        MethodInfo GetEntryByPath,
        MethodInfo GetFile,
        MethodInfo GetEntryByName,
        PropertyInfo IsSymlink);

    private static readonly ConcurrentDictionary<Type, FieldInfo?> Wrapped = new();
    private static readonly ConcurrentDictionary<Type, Accessor?> Accessors = new();

    /// <summary>Returns the link target as stored (e.g. <c>usr/lib</c> or <c>/etc/hosts</c>), or null if not a link.</summary>
    public static string? ReadTarget(DiscFileSystem fs, string path)
    {
        if (PathUtil.IsRoot(path))
        {
            return null;
        }

        if (fs is Archives.ArchiveFileSystem archive)
        {
            return archive.ReadLink(path);
        }

        try
        {
            var vfs = Unwrap(fs);
            var acc = vfs == null ? null : Accessors.GetOrAdd(vfs.GetType(), Build);
            if (acc == null)
            {
                return null;
            }

            var parentPath = PathUtil.GetParent(path);
            object? parent;
            if (PathUtil.IsRoot(parentPath))
            {
                parent = acc.RootDirectory.GetValue(vfs);
            }
            else
            {
                var parentEntry = acc.GetEntryByPath.Invoke(vfs, [parentPath]);
                parent = parentEntry == null ? null : acc.GetFile.Invoke(vfs, [parentEntry]);
            }

            if (parent == null || !acc.GetEntryByName.DeclaringType!.IsInstanceOfType(parent))
            {
                return null;
            }

            var entry = acc.GetEntryByName.Invoke(parent, [PathUtil.GetName(path)]);
            if (entry == null || acc.IsSymlink.GetValue(entry) is not true)
            {
                return null;
            }

            var file = acc.GetFile.Invoke(vfs, [entry]);
            var target = file?.GetType().GetInterfaces()
                .FirstOrDefault(i => i.IsGenericType && i.Name.StartsWith("IVfsSymlink", StringComparison.Ordinal))
                ?.GetProperty("TargetPath")?.GetValue(file) as string;
            return target?.Replace('\\', '/');
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Facades (ext, XFS, Btrfs) keep the real VfsFileSystem in a field typed as DiscFileSystem.</summary>
    private static object? Unwrap(DiscFileSystem fs)
    {
        if (FindVfs(fs.GetType()) != null)
        {
            return fs;
        }

        var field = Wrapped.GetOrAdd(fs.GetType(), t =>
        {
            for (Type? c = t; c != null; c = c.BaseType)
            {
                foreach (var f in c.GetFields(All | BindingFlags.DeclaredOnly))
                {
                    if (typeof(DiscFileSystem).IsAssignableFrom(f.FieldType) && f.GetValue(fs) is DiscFileSystem inner
                        && FindVfs(inner.GetType()) != null)
                    {
                        return f;
                    }
                }
            }

            return null;
        });
        return field?.GetValue(fs);
    }

    private static Accessor? Build(Type type)
    {
        var vfs = FindVfs(type);
        if (vfs == null)
        {
            return null;
        }

        var args = vfs.GetGenericArguments(); // TDirEntry, TFile, TDirectory, TContext
        var root = vfs.GetProperty("RootDirectory", All);
        var byPath = vfs.GetMethods(All).FirstOrDefault(m => m.Name == "GetDirectoryEntry"
            && m.GetParameters() is [{ ParameterType: var p }] && p == typeof(string));
        var getFile = vfs.GetMethods(All).FirstOrDefault(m => m.Name == "GetFile"
            && m.GetParameters() is [{ ParameterType: var p }] && p == args[0]);
        var byName = args[2].GetInterfaces()
            .Where(i => i.IsGenericType && i.Name.StartsWith("IVfsDirectory", StringComparison.Ordinal))
            .Select(i => i.GetMethod("GetEntryByName"))
            .FirstOrDefault(m => m != null);
        var isSymlink = args[0].GetProperty("IsSymlink", All);
        return root == null || byPath == null || getFile == null || byName == null || isSymlink == null
            ? null
            : new Accessor(root, byPath, getFile, byName, isSymlink);
    }

    private static Type? FindVfs(Type? t)
    {
        for (; t != null; t = t.BaseType)
        {
            if (t.IsGenericType && t.GetGenericTypeDefinition().Name == "VfsFileSystem`4")
            {
                return t;
            }
        }

        return null;
    }
}
