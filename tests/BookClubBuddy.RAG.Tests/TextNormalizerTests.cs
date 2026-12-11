using BookClubBuddy.RAG.Ingestion;

namespace BookClubBuddy.RAG.Tests;

[TestClass]
public sealed class TextNormalizerTests
{
    [TestMethod]
    public void Normalize_CanonicalizesLineEndingsAndPreservesParagraphBoundaries()
    {
        var result = new TextNormalizer().Normalize(" First line  \r\n\r\n\r\nSecond line \t\r\n");

        Assert.AreEqual("First line\n\nSecond line", result);
    }
}
