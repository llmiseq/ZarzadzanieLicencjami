using System.Diagnostics;

namespace LicenseManager.Api.Services;

// Tworzy obraz QR z danych do konfiguracji TOTP.
public sealed class OtpQr(ILogger<OtpQr> logger)
{
    public async Task<string?> CreateAsync(string login, string key, CancellationToken ct)
    {
        const string issuer = "Zarządzanie Licencjami";
        var uri = $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(login)}?secret={key}&issuer={Uri.EscapeDataString(issuer)}";
        var start = new ProcessStartInfo("qrencode")
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, CreateNoWindow = true
        };
        foreach (var argument in new[] { "-t", "PNG", "-o", "-", "-s", "5" }) start.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = start };
        try { process.Start(); }
        catch (System.ComponentModel.Win32Exception)
        {
            logger.LogWarning("qrencode is unavailable. Manual authenticator enrollment remains available.");
            return null;
        }
        using var png = new MemoryStream();
        var output = process.StandardOutput.BaseStream.CopyToAsync(png, ct);
        var errors = process.StandardError.ReadToEndAsync(ct);
        try
        {
            await process.StandardInput.WriteAsync(uri.AsMemory(), ct);
            process.StandardInput.Close();
            await Task.WhenAll(output, errors, process.WaitForExitAsync(ct));
            return process.ExitCode == 0 ? $"data:image/png;base64,{Convert.ToBase64String(png.ToArray())}" : null;
        }
        catch (IOException) { return null; }
        finally
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
        }
    }
}
