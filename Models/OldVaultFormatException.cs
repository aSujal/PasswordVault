using System;

namespace PasswordVault.Models;

public class OldVaultFormatException() : Exception(
    "It was last saved by an older version of the app. Open it once with PasswordVault 1.3.1, then update again. Nothing in it was changed.");
