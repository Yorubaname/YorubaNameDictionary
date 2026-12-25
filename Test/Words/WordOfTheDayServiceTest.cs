using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Application.Services.Words;
using FluentAssertions;
using Words.Core.Entities;
using Words.Core.Repositories;
using Xunit;

namespace Test.Words
{
    public class WordOfTheDayServiceTest
    {
        private static readonly DateOnly Day = new(2026, 12, 25);
        private readonly FakeRepository _repository = new();
        private readonly WordOfTheDayService _service;

        public WordOfTheDayServiceTest() => _service = new WordOfTheDayService(_repository);

        [Fact]
        public async Task Keeps_the_same_word_all_day()
        {
            _repository.Eligible.AddRange(Enumerable.Range(0, 50).Select(i => $"w{i}"));
            var first = await _service.GetFor(Day);

            for (var i = 0; i < 10; i++)
            {
                (await _service.GetFor(Day))!.Word.Should().Be(first!.Word);
            }
            first!.Date.Should().Be("2026-12-25");
        }

        [Fact]
        public async Task Shows_every_word_once_before_repeating()
        {
            _repository.Eligible.AddRange(["a", "b", "c", "d"]);
            var words = new List<string>();
            for (var i = 0; i < 12; i++)
            {
                words.Add((await _service.GetFor(Day.AddDays(i)))!.Word);
            }

            foreach (var round in words.Chunk(4))
            {
                round.Should().OnlyHaveUniqueItems();
            }
            words.Zip(words.Skip(1)).Should().OnlyContain(pair => pair.First != pair.Second);
        }

        [Fact]
        public async Task Repeats_the_only_word_there_is()
        {
            _repository.Eligible.Add("a");
            (await _service.GetFor(Day))!.Word.Should().Be("a");
            (await _service.GetFor(Day.AddDays(1)))!.Word.Should().Be("a");
        }

        [Fact]
        public async Task Picks_again_when_the_word_leaves_the_website()
        {
            _repository.Eligible.AddRange(["a", "b"]);
            var first = (await _service.GetFor(Day))!.Word;
            _repository.Eligible.Remove(first);

            var second = (await _service.GetFor(Day))!.Word;
            second.Should().NotBe(first);
            _repository.Days.Should().ContainSingle();
        }

        [Fact]
        public async Task Uses_the_word_another_request_saved_first()
        {
            _repository.Eligible.AddRange(["a", "b", "c"]);
            _repository.BeforeSave = () => _repository.Days["2026-12-25"] = new WordOfTheDay { Id = "2026-12-25", WordId = "c" };
            (await _service.GetFor(Day))!.Word.Should().Be("c");
        }

        [Fact]
        public async Task Has_no_word_when_none_is_eligible()
        {
            (await _service.GetFor(Day)).Should().BeNull();
            _repository.Days.Should().BeEmpty();
        }

        [Theory]
        [InlineData("2026-12-24T22:59:59Z", "2026-12-24")]
        [InlineData("2026-12-24T23:00:00Z", "2026-12-25")]
        public void Days_start_at_midnight_in_Lagos(string utc, string date)
        {
            var instant = DateTime.Parse(utc, null, System.Globalization.DateTimeStyles.AdjustToUniversal);
            LagosTime.DateOf(instant).Should().Be(DateOnly.Parse(date));
            LagosTime.StartOfDayUtc(Day).Should().Be(new DateTime(2026, 12, 24, 23, 0, 0, DateTimeKind.Utc));
        }

        private class FakeRepository : IWordOfTheDayRepository
        {
            public List<string> Eligible { get; } = [];
            public SortedDictionary<string, WordOfTheDay> Days { get; } = [];
            public Action? BeforeSave { get; set; }

            public Task<WordOfTheDay?> FindAsync(string id) => Task.FromResult(Days.GetValueOrDefault(id));
            public Task<WordOfTheDay?> GetLatestAsync() => Task.FromResult(Days.Values.LastOrDefault());
            public Task<List<string>> GetWordIdsInRoundAsync(int round) =>
                Task.FromResult(Days.Values.Where(d => d.Round == round).Select(d => d.WordId).ToList());

            public Task<bool> TrySaveAsync(WordOfTheDay wordOfTheDay, string? replacedWordId)
            {
                BeforeSave?.Invoke();
                if (Days.GetValueOrDefault(wordOfTheDay.Id)?.WordId != replacedWordId)
                {
                    return Task.FromResult(false);
                }
                Days[wordOfTheDay.Id] = wordOfTheDay;
                return Task.FromResult(true);
            }

            public Task<List<string>> GetEligibleWordIdsAsync() => Task.FromResult(Eligible.ToList());
            public Task<WordEntry?> GetEligibleWordAsync(string wordId) => Task.FromResult(Eligible.Contains(wordId)
                ? new WordEntry { Id = wordId, Title = wordId, Definitions = [new Definition { Content = "meaning" }] }
                : null);
        }
    }
}
