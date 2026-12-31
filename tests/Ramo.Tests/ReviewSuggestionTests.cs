using System;
using SourceGit.AI;
using Xunit;

namespace Ramo.Tests
{
    public class ReviewSuggestionTests
    {
        private const string Diff = """
            diff --git a/one b/one
            --- a/one
            +++ b/one
            @@ -1 +1 @@
            -before
            +after
            diff --git a/two b/two
            --- a/two
            +++ b/two
            @@ -1 +1 @@
            -before
            +after
            """;

        [Fact]
        public void GroupReferencesAreResolvedAgainstTheDiff()
        {
            var result = Assert.Single(ReviewSuggestions.ValidateGroups(Diff, """
                [{"title":"One change","reason":"Related","files":[2,1]}]
                """));
            Assert.Equal(new[] { "two", "one" }, result.Paths);
        }

        [Theory]
        [InlineData("[1,1]")]
        [InlineData("[2]")]
        [InlineData("[1,3]")]
        public void GroupCannotDuplicateOmitOrInventAFile(string ids)
        {
            Assert.Throws<InvalidOperationException>(() => ReviewSuggestions.ValidateGroups(Diff,
                $$"""[{"title":"One change","reason":"Related","files":{{ids}}}]"""));
        }

        [Theory]
        [InlineData("{\"replacement\":\"line one\\nline two\"}", "line one\nline two")]
        [InlineData("{\"replacement\":\"\"}", "\n")]
        public void ValidReplacementIsPlainText(string answer, string expected)
        {
            Assert.Equal(expected, ReviewSuggestions.ParseReplacement(answer));
        }

        [Fact]
        public void MarkersAndControlCharactersAreRejected()
        {
            Assert.Throws<InvalidOperationException>(() => ReviewSuggestions.ParseReplacement("""{"replacement":"<<<<<<< HEAD"}"""));
            Assert.Throws<InvalidOperationException>(() => ReviewSuggestions.ParseReplacement("""{"replacement":"a\u0000b"}"""));
        }
    }
}
