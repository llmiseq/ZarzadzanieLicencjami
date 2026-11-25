using System.Diagnostics;
using System.Text.Json;

namespace LicenseManager.Api.Services;

// Przekazuje dane raportu do procesu Python i odbiera gotowy PDF.
public sealed class ReportPdfRenderer(IConfiguration configuration, ILogger<ReportPdfRenderer> logger)
{
    public async Task<byte[]> RenderAsync<T>(T snapshot, CancellationToken ct)
    {
        var script = Path.Combine(AppContext.BaseDirectory, "Reports", "render.py");
        if (!File.Exists(script)) throw new InvalidOperationException("Brak skryptu generatora PDF.");
        var start = new ProcessStartInfo(configuration["ReportPython"] ?? "python3")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(script);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Nie można uruchomić generatora PDF.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        using var stop = timeout.Token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
        });
        using var output = new MemoryStream();
        var copy = process.StandardOutput.BaseStream.CopyToAsync(output, timeout.Token);
        var errors = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await JsonSerializer.SerializeAsync(process.StandardInput.BaseStream, snapshot, cancellationToken: timeout.Token);
        }
        catch (IOException) when (!timeout.IsCancellationRequested)
        {
            // A missing renderer dependency can close stdin before the snapshot has been sent.
        }
        finally { process.StandardInput.Close(); }
        await Task.WhenAll(copy, errors, process.WaitForExitAsync(timeout.Token));
        var pdf = output.ToArray();
        if (process.ExitCode != 0 || !pdf.AsSpan().StartsWith("%PDF-"u8))
        {
            logger.LogError("PDF renderer failed with exit code {ExitCode}: {Stderr}", process.ExitCode, await errors);
            throw new InvalidOperationException("Generator PDF nie zwrócił poprawnego dokumentu.");
        }
        return pdf;
    }
}
