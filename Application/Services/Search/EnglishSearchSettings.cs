namespace Application.Services.Search
{
    /// <summary>Search settings of one site: <c>Words:Search</c> for the dictionary, <c>Names:Search</c> for names.</summary>
    public class EnglishSearchSettings<TEntry>
    {
        /// <summary>English matches scoring below this are dropped.</summary>
        public double MinScore { get; set; } = 0.5;

        /// <summary>English matches scoring below this fraction of the best match are dropped.</summary>
        public double MinRelativeScore { get; set; } = 0.1;

        /// <summary>The most results a search returns, Yoruba and English matches together.</summary>
        public int MaxResults { get; set; } = 20;
    }
}
