using System.Security.Cryptography;

namespace PersonalHealthRecords.Api.Features.Documents;

/// <summary>
/// Content-based file validation for uploads: the declared MIME type must be allowed AND
/// the file must start with the matching magic bytes. Client-provided extensions are
/// never used to decide how a file is stored.
/// </summary>
public static class FileTypeSniffer
{
    public sealed record FileType(string MimeType, string Extension, Func<ReadOnlySpan<byte>, bool> SignatureMatch);

    public static IReadOnlyList<FileType> Allowed { get; } =
    [
        new FileType("application/pdf", "pdf", head => head.StartsWith("%PDF-"u8)),
        new FileType("image/jpeg", "jpg", head => head.StartsWith(JpegSignature)),
        new FileType("image/png", "png", head => head.StartsWith(PngSignature)),
        new FileType("image/webp", "webp", head => head.Length >= 12 && head.StartsWith("RIFF"u8) && head[8..].StartsWith("WEBP"u8)),
    ];

    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static FileType? FindByMimeType(string? mimeType) =>
        Allowed.FirstOrDefault(f => f.MimeType.Equals(mimeType, StringComparison.OrdinalIgnoreCase));

    private static async Task<int> ReadHeadAsync(Stream stream, byte[] head, CancellationToken cancellationToken)
    {
        var read = 0;
        while (read < head.Length)
        {
            var n = await stream.ReadAsync(head.AsMemory(read), cancellationToken);
            if (n == 0)
            {
                break;
            }

            read += n;
        }

        return read;
    }

    /// <summary>
    /// Hashes the upload, then validates declared type, magic bytes and size.
    /// Returns null when the file is rejected (empty, too large, disallowed type, or
    /// content that does not match the declared type).
    /// </summary>
    public static async Task<(string Sha256, FileType FileType)?> ValidateAsync(
        IFormFile file,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        if (file.Length <= 0 || file.Length > maxBytes)
        {
            return null;
        }

        var fileType = FindByMimeType(file.ContentType);
        if (fileType is null)
        {
            return null;
        }

        await using var stream = file.OpenReadStream();
        var head = new byte[16];
        var read = await ReadHeadAsync(stream, head, cancellationToken);
        if (!fileType.SignatureMatch(head.AsSpan(0, read)))
        {
            return null;
        }

        stream.Position = 0;
        var sha256 = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));

        return (sha256, fileType);
    }
}
