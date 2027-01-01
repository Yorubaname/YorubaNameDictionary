using Application.Services.Words;
using FluentAssertions;
using Words.Core.Dto.Response;
using Words.Core.Entities;
using Xunit;
using YorubaOrganization.Core.Entities.Partials;

namespace Test.Words
{
    /// <summary>YDICT-50: the English text shown under a word that English search found.</summary>
    public class EnglishMatchLocatorTest
    {
        [Theory]
        [InlineData("Palace", "palace of kings", "", "palace", "Palace", "Definition")]
        [InlineData("House", "king's house", "", "king", "king's house", "Etymology")]
        [InlineData("Tool", "", "Give me that axe.", "axes", "Give me that axe.", "Example")]
        [InlineData("to run", "", "", "running", "to run", "Definition")]
        [InlineData("To be judged", "", "", "judge", "To be judged", "Definition")]
        [InlineData("Goddess of rivers", "god", "", "god", "god", "Etymology")]
        [InlineData("The outcome", "palace", "", "the palace", "palace", "Etymology")]
        [InlineData("Knives", "blade", "", "knife", "Knives", "Definition")]
        public void Shows_the_text_that_matches_best(
            string definition, string etymology, string example, string query, string text, string field)
        {
            EnglishMatchLocator.Locate(Word(definition, etymology, example), query)
                .Should().Be(new EnglishMatchDto(text, field));
        }

        [Fact]
        public void Matches_only_in_a_definition_needing_review_do_not_count()
        {
            var word = Word("House", "", "");
            word.Definitions.Add(new Definition { Content = "x", EnglishTranslation = "Palace", NeedsReview = true });

            EnglishMatchLocator.Locate(word, "palace").Should().BeNull();
            EnglishMatchLocator.Locate(word, "house").Should().Be(new EnglishMatchDto("House", "Definition"));
        }

        private static WordEntry Word(string definition, string etymology, string example) => new()
        {
            Title = "test",
            Definitions =
            [
                new Definition
                {
                    Content = "x",
                    EnglishTranslation = definition,
                    Examples = [new DefinitionExample { Content = "x", EnglishTranslation = example }]
                }
            ],
            Etymology = [new Etymology("x", etymology)]
        };
    }
}
