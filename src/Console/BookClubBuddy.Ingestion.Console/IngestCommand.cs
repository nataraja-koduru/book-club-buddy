using BookClubBuddy.Application.Ingestion;
using BookClubBuddy.Domain.Books;
using System.CommandLine;

namespace BookClubBuddy.Ingestion.Console;

public sealed class IngestCommand
{
    public Command Create(Func<IngestBookRequest, CancellationToken, Task<int>> execute)
    {
        ArgumentNullException.ThrowIfNull(execute);

        var command = new Command("ingest", "Read, chunk, embed, and index one TXT or Markdown book.");
        var pathArgument = new Argument<FileInfo>("path")
        {
            Description = "Path to a .txt, .md, or .markdown source file."
        };
        var bookIdOption = RequiredOption("--book-id", "Stable identifier for this book.");
        var titleOption = RequiredOption("--title", "Book title.");
        var authorOption = RequiredOption("--author", "Book author.");
        var genreOption = new Option<string?>("--genre") { Description = "Optional genre." };
        var bookTypeOption = new Option<string?>("--book-type")
        {
            Description = "Optional book type: fiction or nonfiction."
        };
        var dryRunOption = new Option<bool>("--dry-run")
        {
            Description = "Read and chunk the source without embedding or writing to Qdrant."
        };
        var verboseOption = new Option<bool>("--verbose")
        {
            Description = "Show structured per-chunk progress after Qdrant writes."
        };

        command.Arguments.Add(pathArgument);
        command.Options.Add(bookIdOption);
        command.Options.Add(titleOption);
        command.Options.Add(authorOption);
        command.Options.Add(genreOption);
        command.Options.Add(bookTypeOption);
        command.Options.Add(dryRunOption);
        command.Options.Add(verboseOption);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var bookTypeText = parseResult.GetValue(bookTypeOption);
            BookType? bookType = null;
            if (!string.IsNullOrWhiteSpace(bookTypeText))
            {
                if (!Enum.TryParse<BookType>(bookTypeText, ignoreCase: true, out var parsedBookType) ||
                    !Enum.IsDefined(parsedBookType))
                {
                    System.Console.Error.WriteLine("--book-type must be either 'fiction' or 'nonfiction'.");
                    return 2;
                }

                bookType = parsedBookType;
            }

            var sourcePath = parseResult.GetValue(pathArgument);
            if (sourcePath is null)
            {
                System.Console.Error.WriteLine("A source file path is required.");
                return 2;
            }

            var metadata = new BookMetadata(
                parseResult.GetValue(bookIdOption) ?? string.Empty,
                parseResult.GetValue(titleOption) ?? string.Empty,
                parseResult.GetValue(authorOption) ?? string.Empty,
                parseResult.GetValue(genreOption),
                bookType);

            if (string.IsNullOrWhiteSpace(metadata.BookId) ||
                string.IsNullOrWhiteSpace(metadata.Title) ||
                string.IsNullOrWhiteSpace(metadata.Author))
            {
                System.Console.Error.WriteLine("--book-id, --title, and --author must not be empty.");
                return 2;
            }

            return await execute(
                new IngestBookRequest(
                    sourcePath.FullName,
                    metadata,
                    parseResult.GetValue(dryRunOption),
                    parseResult.GetValue(verboseOption)),
                cancellationToken).ConfigureAwait(false);
        });

        return command;
    }

    private static Option<string> RequiredOption(string name, string description) =>
        new(name)
        {
            Required = true,
            Description = description
        };
}
