namespace Words.Core.Entities
{
    /// <summary>The word shown on one day.</summary>
    public class WordOfTheDay
    {
        /// <summary>The day in Lagos, as yyyy-MM-dd. Being the id, it allows one word a day.</summary>
        public required string Id { get; set; }
        public required string WordId { get; set; }

        /// <summary>Goes up by one each time every eligible word has been shown.</summary>
        public int Round { get; set; } = 1;
    }
}
