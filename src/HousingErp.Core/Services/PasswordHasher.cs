using System.Security.Cryptography;
using System.Text;

namespace HousingErp.Core.Services;

/// <summary>
/// PBKDF2-HMAC-SHA256 によるパスワードハッシュ。
///
/// 保存形式は "pbkdf2$&lt;反復回数&gt;$&lt;ソルト(Base64)&gt;$&lt;ハッシュ(Base64)&gt;" の 1 列。
/// ソルトを同じ文字列に含めるため、パスワード列だけで検証できる。
/// </summary>
public static class PasswordHasher
{
    public const int Iterations = 100_000;
    public const int SaltSize = 16;
    public const int KeySize = 32;

    public static string Create(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Derive(password, salt, Iterations);
        return $"pbkdf2${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    private static byte[] Derive(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password ?? ""), salt, iterations, HashAlgorithmName.SHA256, KeySize);

    /// <summary>保存された文字列と照合する。形式が壊れている場合は false。</summary>
    public static bool Verify(string password, string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return false;

        var parts = stored.Split('$');
        if (parts.Length != 4 || parts[0] != "pbkdf2") return false;
        if (!int.TryParse(parts[1], out var iterations) || iterations <= 0) return false;

        byte[] salt, expected;
        try
        {
            salt = Convert.FromBase64String(parts[2]);
            expected = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException)
        {
            return false;
        }

        var actual = Derive(password, salt, iterations);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    /// <summary>パスワードの強度チェック。問題がなければ null。</summary>
    public static string? ValidateStrength(string password)
    {
        if (string.IsNullOrEmpty(password)) return "パスワードを入力してください。";
        if (password.Length < 8) return "パスワードは8文字以上にしてください。";
        if (password.Length > 128) return "パスワードは128文字以内にしてください。";

        var kinds = (password.Any(char.IsUpper) ? 1 : 0)
                  + (password.Any(char.IsLower) ? 1 : 0)
                  + (password.Any(char.IsDigit) ? 1 : 0)
                  + (password.Any(c => !char.IsLetterOrDigit(c)) ? 1 : 0);

        return kinds < 3
            ? "英大文字・英小文字・数字・記号のうち3種類以上を含めてください。"
            : null;
    }
}
