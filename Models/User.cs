using LiteDB;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PasswordVault.Models;

public enum BackupFrequency
{
    Manual = 0,
    OnLogin = 1,
    Daily = 2,
    Weekly = 3
}

public class User
{
    [BsonId]
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Username { get; set; } = string.Empty;
    // Legacy (pre-v2) vaults only: the raw Argon2 output, which was also the vault.db
    // password. Cleared when the vault is migrated on the next unlock.
    public string PasswordHash { get; set; } = string.Empty;
    public byte[] PasswordSalt { get; set; } = [];

    // v2: an HKDF output used only to check the master password. The vault.db key is a
    // separate HKDF output that is never written to disk.
    public string PasswordVerifier { get; set; } = string.Empty;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool UsesLegacyKeyFormat => string.IsNullOrEmpty(PasswordVerifier);

    public string ThemeName { get; set; } = "System";
    public bool BiometricUnlockEnabled { get; set; } = false;
    public TimeSpan AutoLockTimeMinutes { get; set; } = TimeSpan.FromMinutes(5);

    public bool AutoBackupEnabled { get; set; } = true;
    public BackupFrequency BackupFrequency { get; set; } = BackupFrequency.OnLogin;
    public string? BackupLocation { get; set; }
    public int BackupRetentionCount { get; set; } = 7;
    public DateTime? LastBackupAt { get; set; }

    // Warning before a document is decrypted to a temp file to "Open externally" shown only once
    public bool HasAcceptedDocumentOpenWarning { get; set; } = false;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastLogin { get; set; } = DateTime.UtcNow;
}