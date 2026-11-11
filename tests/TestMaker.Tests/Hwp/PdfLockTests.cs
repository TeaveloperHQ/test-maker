using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using TestMaker.Hwp;

namespace TestMaker.Tests.Hwp;

public sealed class PdfLockTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("testmaker_pdf_").FullName;

    public void Dispose()
    {
        try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
    }

    string BlankPdf()
    {
        var path = Path.Combine(dir, "a.pdf");
        using var doc = new PdfDocument();
        doc.AddPage();
        doc.Save(path);
        return path;
    }

    [Fact]
    public void Locked_pdf_opens_only_with_the_password()
    {
        var path = BlankPdf();
        Assert.False(PdfLock.IsProtected(path));

        PdfLock.Protect(path, "right-pw");

        Assert.True(PdfLock.IsProtected(path));
        Assert.ThrowsAny<Exception>(() => PdfReader.Open(path, PdfDocumentOpenMode.Import).Dispose());
        Assert.ThrowsAny<Exception>(() => PdfReader.Open(path, "wrong-pw", PdfDocumentOpenMode.Import).Dispose());
        using var ok = PdfReader.Open(path, "right-pw", PdfDocumentOpenMode.Import);
        Assert.Equal(1, ok.PageCount);
    }
}
