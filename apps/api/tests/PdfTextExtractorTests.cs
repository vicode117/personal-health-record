using System.IO.Compression;
using System.Text;
using PersonalHealthRecords.Api.Features.Ai;

namespace PersonalHealthRecords.Api.Tests;

/// <summary>Unit tests for the dependency-free PDF text extractor.</summary>
public sealed class PdfTextExtractorTests
{
    private static byte[] Zlib(string text)
    {
        using var output = new MemoryStream();
        output.WriteByte(0x78);
        output.WriteByte(0x9C);
        using (var zlib = new ZLibStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            zlib.Write(Encoding.Latin1.GetBytes(text));
        }

        return output.ToArray();
    }

    private static byte[] Pdf(byte[] streamBytes, bool flate = true) => Encoding.Latin1.GetBytes(
        "%PDF-1.4\n"
        + "1 0 obj\n<< /Length " + streamBytes.Length + (flate ? " /Filter /FlateDecode" : "")
        + " >>\nstream\n").Concat(streamBytes)
        .Concat(Encoding.Latin1.GetBytes("\nendstream\nendobj\n%%EOF\n")).ToArray();

    [Fact]
    public void Extracts_text_from_flate_compressed_streams()
    {
        var content = "BT /F1 12 Tf 72 720 Td (Glucose 5.7 mmol/L) Tj 0 -20 Td (Reference range 3.9-5.6) Tj ET";
        var pdf = Pdf(Zlib(content));

        var text = PdfTextExtractor.ExtractText(pdf);

        Assert.NotNull(text);
        Assert.Contains("Glucose 5.7 mmol/L", text);
        Assert.Contains("Reference range 3.9-5.6", text);
    }

    [Fact]
    public void Extracts_text_from_uncompressed_streams()
    {
        var content = "BT /F1 12 Tf 72 720 Td (Hemoglobin 145 g/L) Tj ET";
        var pdf = Pdf(Encoding.Latin1.GetBytes(content), flate: false);

        var text = PdfTextExtractor.ExtractText(pdf);

        Assert.NotNull(text);
        Assert.Contains("Hemoglobin 145 g/L", text);
    }

    [Fact]
    public void Handles_escaped_parentheses()
    {
        var content = @"BT /F1 12 Tf 72 720 Td (Result \(negative\) value) Tj ET";
        var pdf = Pdf(Zlib(content));

        var text = PdfTextExtractor.ExtractText(pdf);

        Assert.NotNull(text);
        Assert.Contains("Result (negative) value", text);
    }

    [Fact]
    public void Returns_null_for_pdfs_without_a_text_layer()
    {
        // A single stream with no text-showing operators (e.g. a scanned image).
        var imageBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x00, 0x01, 0x02, 0x03 };
        var streamBytes = Encoding.Latin1.GetBytes("q 100 0 0 100 0 0 cm /Im1 Do Q\n")
            .Concat(imageBytes).ToArray();
        var pdf = Pdf(Zlib(Encoding.Latin1.GetString(streamBytes)));

        Assert.Null(PdfTextExtractor.ExtractText(pdf));
    }

    [Fact]
    public void Returns_null_for_non_pdf_input()
    {
        Assert.Null(PdfTextExtractor.ExtractText([0x1F, 0x8B, 0x08, 0x00, 0x00]));
    }
}
