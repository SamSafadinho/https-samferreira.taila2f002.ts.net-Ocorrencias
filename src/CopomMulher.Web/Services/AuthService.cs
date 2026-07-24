using CopomMulher.Web.Infrastructure;
using System.Security.Cryptography;

namespace CopomMulher.Web.Services;

public sealed record AuthenticatedUser(string UserName, string DisplayName, string Role, bool MustChangePassword);

public sealed class AuthService(MonitoringDatabase database)
{
    public AuthenticatedUser? Validate(string username, string password)
    {
        using var db = database.Open();
        var row = db.Query("SELECT username,display_name,password_hash,role,must_change_password FROM users WHERE username=? AND active=1;", username.Trim()).SingleOrDefault();
        if (row is null || !PasswordHasher.Verify(password, Convert.ToString(row["password_hash"]) ?? "")) return null;
        return new AuthenticatedUser(Convert.ToString(row["username"]) ?? "", Convert.ToString(row["display_name"]) ?? "",
            Convert.ToString(row["role"]) ?? "Operador", Convert.ToInt32(row["must_change_password"] ?? 0) == 1);
    }

    public bool ChangePassword(string username, string currentPassword, string newPassword)
    {
        using var db = database.Open();
        var stored = Convert.ToString(db.Scalar("SELECT password_hash FROM users WHERE username=? AND active=1;", username)) ?? "";
        if (!PasswordHasher.Verify(currentPassword, stored)) return false;
        db.Execute("UPDATE users SET password_hash=?,must_change_password=0 WHERE username=?;",
            PasswordHasher.Hash(newPassword), username);
        return true;
    }
}

public static class PasswordHasher
{
    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 120_000, HashAlgorithmName.SHA256, 32);
        return $"120000.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string password, string stored)
    {
        var parts = stored.Split('.');
        if (parts.Length != 3 || !int.TryParse(parts[0], out var iterations)) return false;
        var salt = Convert.FromBase64String(parts[1]);
        var expected = Convert.FromBase64String(parts[2]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}
