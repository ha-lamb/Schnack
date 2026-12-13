using System.Net.Http;
using System.Security.Cryptography;

namespace Schnack.Services.Internal;

internal static class FileDownload
{
    /// <summary>
    /// Lädt nach <c>.tmp</c> und verschiebt erst am Ende: ein abgebrochener Download darf nie
    /// als vorhandenes Modell gelten. Mit <paramref name="sha256"/> zusätzlich gegen eine
    /// beim Anbieter geänderte Datei gesichert.
    /// </summary>
    public static async Task ToFileAsync(HttpClient client, string url, string destPath, string? sha256,
        IProgress<double>? progress, CancellationToken ct)
    {
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength ?? -1L;
        var tmpPath = destPath + ".tmp";

        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var src = await response.Content.ReadAsStreamAsync(ct))
            await using (var dest = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920))
            {
                var buffer = new byte[81920];
                long downloaded = 0;
                int read;
                while ((read = await src.ReadAsync(buffer, ct)) > 0)
                {
                    hash.AppendData(buffer, 0, read);
                    await dest.WriteAsync(buffer.AsMemory(0, read), ct);
                    downloaded += read;
                    if (totalBytes > 0)
                        progress?.Report((double)downloaded / totalBytes);
                }
            }

            if (sha256 != null && !Convert.ToHexString(hash.GetHashAndReset())
                    .Equals(sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Downloaded file does not match the expected checksum");

            File.Move(tmpPath, destPath, overwrite: true);
        }
        catch
        {
            if (File.Exists(tmpPath))
                File.Delete(tmpPath);
            throw;
        }
    }
}
