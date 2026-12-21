using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace KotoList.Sync;

/// <summary>
/// この PC（Windows のインストール）を見分けるための値。端末の ID を覚えたファイルが、
/// 別の PC に移ったことに気づくために使う（同期の形式 2.5）。かんたんルーレットの <c>MachineKey</c> を元にした。
/// Windows の <c>MachineGuid</c> をそのままは覚えず、SHA-256 のハッシュにする。
/// </summary>
public static class MachineKey
{
    private const string CryptographyKey = @"SOFTWARE\Microsoft\Cryptography";
    private const string MachineGuidName = "MachineGuid";

    /// <summary>この PC を見分けるための値（16 進数の文字列）。Windows 以外や、取得できないときは null。</summary>
    public static string? GetCurrent()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            // 32 ビットのアプリでも 64 ビットの場所を読む（WOW6432Node には無いため）
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(CryptographyKey);
            if (key?.GetValue(MachineGuidName) is not string machineGuid || string.IsNullOrWhiteSpace(machineGuid))
            {
                return null;
            }

            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(machineGuid.Trim().ToLowerInvariant()));
            return Convert.ToHexStringLower(hash);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }
}
