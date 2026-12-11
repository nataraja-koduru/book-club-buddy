using BookClubBuddy.Domain.Books;
using BookClubBuddy.RAG.Ingestion;

namespace BookClubBuddy.RAG.Tests;

[TestClass]
public sealed class TextBookDocumentReaderTests
{
    private readonly TextBookDocumentReader _reader = new(new TextNormalizer());

    [TestMethod]
    public async Task ReadMarkdown_PreservesHeadingStructureAndIgnoresFencedHeadings()
    {
        using var file = new TemporaryTextFile(".md", """
            # Book Title

            Opening paragraph.

            ## Chapter 1: Arrival

            A first scene.

            ```markdown
            ## Not a section
            ```

            ### The Station

            A second scene.
            """);

        var document = await _reader.ReadAsync(file.Path, Metadata(), CancellationToken.None);

        Assert.AreEqual(3, document.Sections.Count);
        Assert.AreEqual("Book Title", document.Sections[0].ChapterTitle);
        StringAssert.Contains(document.Sections[0].Text, "Opening paragraph.");
        Assert.AreEqual("Book Title", document.Sections[1].ChapterTitle);
        Assert.AreEqual("Chapter 1: Arrival", document.Sections[1].SectionTitle);
        StringAssert.Contains(document.Sections[1].Text, "## Not a section");
        Assert.AreEqual("The Station", document.Sections[2].SectionTitle);
        StringAssert.Contains(document.Sections[2].Text, "A second scene.");
        foreach (var section in document.Sections)
        {
            Assert.IsNull(section.PageStart);
        }
    }

    [TestMethod]
    public async Task ReadText_DetectsChapterAndPartHeadingsAndKeepsParagraphs()
    {
        using var file = new TemporaryTextFile(".txt", """
            Preface text.

            Chapter 1: First Steps

            A paragraph.

            Part II: New Ideas

            Chapter 2 - Next

            Another paragraph.
            """);

        var document = await _reader.ReadAsync(file.Path, Metadata(), CancellationToken.None);

        Assert.AreEqual(3, document.Sections.Count);
        Assert.IsNull(document.Sections[0].ChapterId);
        Assert.AreEqual("chapter-1", document.Sections[1].ChapterId);
        Assert.AreEqual("Chapter 1: First Steps", document.Sections[1].ChapterTitle);
        Assert.AreEqual("part-ii", document.Sections[2].ChapterId);
        Assert.AreEqual("Part II: New Ideas", document.Sections[2].ChapterTitle);
        Assert.AreEqual("Chapter 2: Next", document.Sections[2].SectionTitle);
    }

    [TestMethod]
    public async Task ReadAsync_RejectsUnsupportedExtensionsAndEmptyContent()
    {
        using var unsupported = new TemporaryTextFile(".pdf", "not parsed");
        using var empty = new TemporaryTextFile(".md", " \r\n\r\n ");

        await Assert.ThrowsAsync<NotSupportedException>(() =>
            _reader.ReadAsync(unsupported.Path, Metadata(), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            _reader.ReadAsync(empty.Path, Metadata(), CancellationToken.None));
    }

    private static BookMetadata Metadata() =>
        new("book-1", "Book Title", "Author", "History", BookType.Nonfiction);
}
