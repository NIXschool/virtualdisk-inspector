# Encrypted volumes (LUKS, BitLocker)

**English** · [Deutsch](Verschluesselte-Volumes)

Encrypted volumes are shown with a lock icon. LUKS1 and LUKS2 can be unlocked – also inside partitions and with LVM
inside, the typical layout of an encrypted Linux installation (partition → LUKS → LVM → ext4) – as well as BitLocker
volumes of Windows 7 and later (also inside VHD/VHDX files and BitLocker To Go on USB sticks).

## Unlocking

1. Double-click the encrypted volume (or right-click → **Unlock…**, or the button in the preview pane).
2. Enter the passphrase – or choose a **key file** (its raw content is used, like `cryptsetup --key-file`).
   BitLocker: the password, the 48-digit **recovery key** (with or without dashes) or a **.BEK** key file.
3. Click **Unlock**. Key derivation takes a few seconds (Argon2 with 1 GiB memory ≈ 2–4 s; BitLocker < 1 s).

After unlocking, the volumes inside (file system, partitions or LVM volumes) appear below the encrypted volume and the
root file system is opened. Command line: see [Command line](Command-Line).

## Supported – LUKS

| | |
|---|---|
| Versions | LUKS1, LUKS2, LUKS-encrypted QCOW2 |
| Key derivation | PBKDF2 (SHA-1/256/384/512), Argon2i, Argon2id |
| Ciphers | aes-xts-plain64/plain, aes-cbc-essiv:sha256, aes-cbc-plain64/plain |
| Sector sizes | 512 and 4096 bytes |

Not supported: other ciphers (Serpent, Twofish), detached headers.

## Supported – BitLocker

| | |
|---|---|
| Versions | Windows 7 – 11, BitLocker To Go (FAT32 sticks; exFAT is decrypted but can only be exported raw) |
| Protectors | password, recovery key, .BEK key file (startup or recovery key), suspended protection |
| Ciphers | AES-XTS-128/256, AES-CBC-128/256, AES-CBC with Elephant diffuser (Windows 7) |
| Modes | full encryption, “used disk space only” (encrypt-on-write), 512/4096-byte sectors |

Not supported: TPM-only protection – Windows always creates a recovery key, use that one (Microsoft account, Active
Directory/Entra ID or the printout); BitLocker of Windows Vista.

Free space of a “used disk space only” volume was never encrypted and therefore reads as random data after decryption –
this does not affect any files.

## Security

- Passphrases and keys are kept **in memory only** and wiped after use. Nothing is stored.
- **Brute-force brake:** after every failed attempt the next attempt for that volume is delayed –
  3 s, 6 s, 12 s, 24 s … up to 5 minutes. During the delay even the correct passphrase is refused and the dialog shows a
  countdown. The counter is stored per volume (as a hash) in the user profile, applies to GUI and command line and
  survives restarts; it is reset after a successful unlock.
- The brake protects attempts made through this application. The cryptographic protection of a LUKS or BitLocker volume
  itself is its deliberately slow key derivation – use strong passphrases.
