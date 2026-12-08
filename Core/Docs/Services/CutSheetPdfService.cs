using System;
using System.Collections.Generic;
using System.IO;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

using TurboSuite.Docs.Models;

namespace TurboSuite.Docs.Services;

public static class CutSheetPdfService
{
    // Install the PDFsharp font resolver before any XFont/XGraphics render (PDFsharp 6.x core
    // has no built-in system-font resolution). Idempotent; runs once before any static entry.
    static CutSheetPdfService() => PdfFontResolver.EnsureRegistered();

    private const double HeaderHeight = 79;
    private const double FooterHeight = 28;
    private const double Margin = 36;
    private const double ContentScale = 0.88;

    /// <summary>
    /// Binds the fixture package: every page of every sheet scaled into a company header (logo, project,
    /// date, Type Mark, catalog number) and footer. A type's sheets run back to back under the same stamp,
    /// in list order. A sheet that could not be fetched, or is password-protected, gets a stamped notice
    /// page naming its source in its place, so the type's other sheets still bind. A type with no source
    /// at all binds one blank stamped page (a slot to print the sheet into).
    /// </summary>
    public static void MergeAndStamp(
        IReadOnlyList<CutSheetEntry> entries,
        DocsSettings settings,
        string projectName,
        string outputPath)
    {
        using var output = new PdfDocument();
        output.Info.Title = $"{projectName} Cut Sheets";

        // Logo stream must stay alive until after Save() — XPdfForm reads lazily
        LoadLogo(settings.LogoFilePath, out var logo, out var logoStream);
        string dateText = !string.IsNullOrWhiteSpace(settings.HeaderDate)
            ? settings.HeaderDate
            : DateTime.Now.ToString("MMM dd, yyyy");

        foreach (var entry in entries)
        {
            string typeMark = entry.TypeMark;
            string catalogNumber = entry.CatalogNumber;
            int entryStart = output.PageCount;
            var sheetStarts = new List<int>();

            if (entry.Sheets.Count == 0)
            {
                // Blank page with header, footer, and catalog number
                var page = output.AddPage();
                using var gfx = XGraphics.FromPdfPage(page);

                gfx.DrawRectangle(XBrushes.White, 0, 0, page.Width.Point, page.Height.Point);
                DrawHeader(gfx, page, logo, projectName, typeMark, dateText, catalogNumber);
                DrawFooter(gfx, page, settings);
            }

            foreach (var sheet in entry.Sheets)
            {
                sheetStarts.Add(output.PageCount);

                if (sheet.Data == null)
                {
                    AddStampedNotice(output, logo, projectName, typeMark, dateText, catalogNumber, settings,
                        "This cut sheet could not be retrieved.",
                        "Open the link below to download it manually.",
                        sheet.Source);
                    continue;
                }

                try
                {
                    using var formStream = new MemoryStream(sheet.Data);
                    var form = XPdfForm.FromStream(formStream);
                    int pageCount = form.PageCount;

                    for (int i = 0; i < pageCount; i++)
                    {
                        form.PageIndex = i;
                        var page = output.AddPage();
                        page.Width = XUnit.FromPoint(form.PointWidth);
                        page.Height = XUnit.FromPoint(form.PointHeight);

                        using var gfx = XGraphics.FromPdfPage(page);
                        double pageWidth = page.Width.Point;
                        double pageHeight = page.Height.Point;

                        double drawWidth = form.PointWidth * ContentScale;
                        double drawHeight = form.PointHeight * ContentScale;
                        double drawX = (pageWidth - drawWidth) / 2;
                        double drawY = HeaderHeight + (pageHeight - HeaderHeight - FooterHeight - drawHeight) / 2;

                        DrawScaledForm(gfx, form, drawX, drawY, drawWidth, drawHeight);
                        DrawHeader(gfx, page, logo, projectName, typeMark, dateText, catalogNumber);
                        DrawFooter(gfx, page, settings);
                    }
                }
                catch (PdfSharp.Pdf.IO.PdfReaderException)
                {
                    // Owner-password-protected PDF — render placeholder page
                    AddStampedNotice(output, logo, projectName, typeMark, dateText, catalogNumber, settings,
                        "This cut sheet PDF is password-protected and cannot be embedded.",
                        "Print this page separately from the manufacturer's website.",
                        sheet.Source);
                }
            }

            AddBookmarks(output, typeMark, entryStart, sheetStarts);
        }

        output.Save(outputPath);
        logoStream?.Dispose();
    }

    /// <summary>
    /// Binds control-part cutsheets <b>as-is</b> — pages at natural size, no header/footer stamp — with
    /// a per-entry bookmark (and a child per sheet when an entry has several). Used by the Cut Sheets tab's
    /// Control Package mode, where the downloaded PDF is the deliverable and the firm stamp is unwanted.
    /// Mirrors <see cref="MergeAndStamp"/>'s password/failed-download fallbacks per sheet (every entry
    /// reaching here was meant to have a PDF — the VM drops "no cutsheet" rows before calling), minus all
    /// the stamping.
    /// </summary>
    public static void MergePlain(
        IReadOnlyList<CutSheetEntry> entries,
        string projectName,
        string outputPath)
    {
        using var output = new PdfDocument();
        output.Info.Title = $"{projectName} Control Cut Sheets";

        foreach (var entry in entries)
        {
            int entryStart = output.PageCount;
            var sheetStarts = new List<int>();

            foreach (var sheet in entry.Sheets)
            {
                sheetStarts.Add(output.PageCount);

                if (sheet.Data == null)
                {
                    DrawPlainNotice(output,
                        "This cut sheet could not be retrieved.",
                        "Open the link below to download it manually.",
                        sheet.Source);
                    continue;
                }

                try
                {
                    using var formStream = new MemoryStream(sheet.Data);
                    var form = XPdfForm.FromStream(formStream);
                    for (int i = 0; i < form.PageCount; i++)
                    {
                        form.PageIndex = i;
                        var page = output.AddPage();
                        page.Width = XUnit.FromPoint(form.PointWidth);
                        page.Height = XUnit.FromPoint(form.PointHeight);
                        using var gfx = XGraphics.FromPdfPage(page);
                        gfx.DrawImage(form, 0, 0, form.PointWidth, form.PointHeight);
                    }
                }
                catch (PdfSharp.Pdf.IO.PdfReaderException)
                {
                    DrawPlainNotice(output,
                        "This cut sheet PDF is password-protected and cannot be embedded.",
                        "Print this page separately from the manufacturer's website.",
                        sheet.Source);
                }
            }

            AddBookmarks(output, entry.TypeMark, entryStart, sheetStarts);
        }

        // PDFsharp cannot save a page-less document; guarantee at least one.
        if (output.PageCount == 0) output.AddPage();

        output.Save(outputPath);
    }

    /// <summary>One bookmark for the entry at its first page; when it bound more than one sheet, a child
    /// per sheet ("1 of 3", …) at that sheet's first page. A sheet that added no page (an empty PDF) is
    /// skipped rather than pointing past the end.</summary>
    private static void AddBookmarks(PdfDocument output, string typeMark, int entryStart, List<int> sheetStarts)
    {
        if (string.IsNullOrWhiteSpace(typeMark) || output.PageCount <= entryStart) return;

        var parent = output.Outlines.Add(typeMark, output.Pages[entryStart]);
        if (sheetStarts.Count < 2) return;

        for (int k = 0; k < sheetStarts.Count; k++)
        {
            int index = sheetStarts[k];
            if (index < output.PageCount)
                parent.Outlines.Add($"{k + 1} of {sheetStarts.Count}", output.Pages[index]);
        }
    }

    /// <summary>A stamped (header + footer) page carrying a two-line notice and the sheet's source — the
    /// fixture-package stand-in for a sheet that failed to download or is password-protected.</summary>
    private static void AddStampedNotice(PdfDocument output, XImage? logo, string projectName,
        string typeMark, string dateText, string catalogNumber, DocsSettings settings,
        string line1, string line2, string source)
    {
        var page = output.AddPage();
        using var gfx = XGraphics.FromPdfPage(page);
        gfx.DrawRectangle(XBrushes.White, 0, 0, page.Width.Point, page.Height.Point);
        DrawHeader(gfx, page, logo, projectName, typeMark, dateText, catalogNumber);
        DrawNotice(gfx, page, line1, line2, source);
        DrawFooter(gfx, page, settings);
    }

    /// <summary>A full-page, letter-size notice for a plain-merge entry whose PDF was password-protected
    /// or could not be fetched — the stamp-less analogue of <see cref="DrawNotice"/>.</summary>
    private static void DrawPlainNotice(PdfDocument output, string line1, string line2, string url)
    {
        var page = output.AddPage();
        page.Width = XUnit.FromPoint(612);   // US Letter
        page.Height = XUnit.FromPoint(792);
        using var gfx = XGraphics.FromPdfPage(page);
        gfx.DrawRectangle(XBrushes.White, 0, 0, page.Width.Point, page.Height.Point);

        double w = page.Width.Point;
        double centerY = page.Height.Point / 2;
        var font = new XFont("Segoe UI", 11);
        var brush = new XSolidBrush(XColor.FromGrayScale(0.45));

        gfx.DrawString(line1, font, brush, new XPoint(w / 2, centerY - 10), XStringFormats.TopCenter);
        gfx.DrawString(line2, font, brush, new XPoint(w / 2, centerY + 10), XStringFormats.TopCenter);

        if (!string.IsNullOrWhiteSpace(url))
        {
            var urlFont = new XFont("Segoe UI", 9);
            var urlBrush = new XSolidBrush(XColor.FromArgb(0x33, 0x66, 0xCC));
            gfx.DrawString(url, urlFont, urlBrush, new XPoint(w / 2, centerY + 34), XStringFormats.TopCenter);
        }
    }

    /// <summary>
    /// Draws an XPdfForm at the specified rectangle using a coordinate transform.
    /// DrawImage is passed the form's NATURAL dimensions and the TranslateTransform +
    /// ScaleTransform does all the sizing — so this is agnostic to whether the renderer
    /// honors width/height on DrawImage(XPdfForm,...) (PdfSharpCore ignored them; PDFsharp
    /// 6.x honors them, but here the args equal the natural size, so the result is identical).
    /// </summary>
    private static void DrawScaledForm(XGraphics gfx, XPdfForm form, double x, double y, double width, double height)
    {
        if (form.PointWidth <= 0 || form.PointHeight <= 0) return;

        var state = gfx.Save();
        gfx.TranslateTransform(x, y);
        gfx.ScaleTransform(width / form.PointWidth, height / form.PointHeight);
        gfx.DrawImage(form, 0, 0, form.PointWidth, form.PointHeight);
        gfx.Restore(state);
    }

    private static void DrawHeader(XGraphics gfx, PdfPage page, XImage? logo,
        string projectName, string typeMark, string headerDate, string catalogNumber)
    {
        double pageWidth = page.Width.Point;

        gfx.DrawRectangle(XBrushes.White, 0, 0, pageWidth, HeaderHeight);

        // Left: logo — top-aligned with project name
        double logoX = Margin;
        double logoY = 18;
        double logoHeight = 45;
        if (logo is XPdfForm pdfLogo)
        {
            double logoWidth = pdfLogo.PointWidth * (logoHeight / pdfLogo.PointHeight);
            DrawScaledForm(gfx, pdfLogo, logoX, logoY, logoWidth, logoHeight);
        }
        else if (logo != null)
        {
            double logoWidth = (double)logo.PixelWidth * (logoHeight / logo.PixelHeight);
            gfx.DrawImage(logo, logoX, logoY, logoWidth, logoHeight);
        }

        // Center: project name + date
        double centerX = pageWidth / 2;
        var fontBold = new XFont("Segoe UI", 11, XFontStyleEx.Bold);
        var fontDate = new XFont("Segoe UI Light", 9);
        var dateBrush = new XSolidBrush(XColor.FromGrayScale(0.4));

        gfx.DrawString(projectName, fontBold, XBrushes.Black,
            new XPoint(centerX, 31), XStringFormats.TopCenter);
        gfx.DrawString(headerDate, fontDate, dateBrush,
            new XPoint(centerX, 45), XStringFormats.TopCenter);

        // Right: type mark only (no label)
        double rightEdge = pageWidth - Margin;
        var fontTypeMark = new XFont("Segoe UI", 28, XFontStyleEx.Bold);
        gfx.DrawString(typeMark, fontTypeMark, XBrushes.Black,
            new XPoint(rightEdge, 24), XStringFormats.TopRight);

        var pen = new XPen(XColor.FromGrayScale(0.75), 0.25);
        gfx.DrawLine(pen, Margin, 64, pageWidth - Margin, 64);

        // Catalog number line — right-justified below first rule
        if (!string.IsNullOrWhiteSpace(catalogNumber))
        {
            gfx.DrawString(catalogNumber, fontDate, dateBrush,
                new XPoint(rightEdge, 63.6), XStringFormats.TopRight);
        }

        gfx.DrawLine(pen, Margin, HeaderHeight - 2, pageWidth - Margin, HeaderHeight - 2);
    }

    private static void DrawFooter(XGraphics gfx, PdfPage page, DocsSettings settings)
    {
        double w = page.Width.Point;
        double fTop = page.Height.Point - FooterHeight;

        gfx.DrawRectangle(XBrushes.White, 0, fTop, w, FooterHeight);

        gfx.DrawLine(new XPen(XColor.FromGrayScale(0.8), 0.25),
            Margin, fTop + 2, w - Margin, fTop + 2);

        // All info on one line, centered, em-dash separated
        var font = new XFont("Segoe UI Light", 7.5);
        var brush = new XSolidBrush(XColor.FromGrayScale(0.45));

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(settings.CompanyAddress)) parts.Add(settings.CompanyAddress);
        if (!string.IsNullOrWhiteSpace(settings.CompanyPhone)) parts.Add(settings.CompanyPhone);
        if (!string.IsNullOrWhiteSpace(settings.CompanyEmail)) parts.Add(settings.CompanyEmail);
        if (!string.IsNullOrWhiteSpace(settings.CompanyWebsite)) parts.Add(settings.CompanyWebsite);

        if (parts.Count > 0)
        {
            gfx.DrawString(string.Join("    |    ", parts), font, brush,
                new XPoint(w / 2, fTop + 10), XStringFormats.TopCenter);
        }
    }

    private static void DrawNotice(XGraphics gfx, PdfPage page, string line1, string line2, string source)
    {
        double w = page.Width.Point;
        double h = page.Height.Point;
        double centerY = HeaderHeight + (h - HeaderHeight - FooterHeight) / 2;

        var font = new XFont("Segoe UI", 11);
        var brush = new XSolidBrush(XColor.FromGrayScale(0.45));

        gfx.DrawString(line1, font, brush, new XPoint(w / 2, centerY - 10), XStringFormats.TopCenter);
        gfx.DrawString(line2, font, brush, new XPoint(w / 2, centerY + 10), XStringFormats.TopCenter);

        if (!string.IsNullOrWhiteSpace(source))
        {
            var urlFont = new XFont("Segoe UI", 9);
            var urlBrush = new XSolidBrush(XColor.FromArgb(0x33, 0x66, 0xCC));
            gfx.DrawString(source, urlFont, urlBrush,
                new XPoint(w / 2, centerY + 32), XStringFormats.TopCenter);
        }
    }

    /// <summary>
    /// Loads a logo from the given path. PDF logos must be flattened (no annotations/markups).
    /// The caller must keep <paramref name="stream"/> alive until after the output PDF is saved.
    /// </summary>
    private static void LoadLogo(string path, out XImage? logo, out MemoryStream? stream)
    {
        logo = null;
        stream = null;
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;

            if (path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                stream = new MemoryStream(File.ReadAllBytes(path));
                logo = XPdfForm.FromStream(stream);
            }
            else
            {
                logo = XImage.FromFile(path);
            }
        }
        catch
        {
            // logo remains null — header renders without it
        }
    }
}
