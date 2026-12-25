namespace Application.Services.Words
{
    /// <summary>
    /// Days on the dictionary start at midnight in Lagos. Nigeria is UTC+1 all year, so a fixed offset is
    /// enough and doesn't depend on the time zone data installed in the container.
    /// </summary>
    public static class LagosTime
    {
        private static readonly TimeSpan Offset = TimeSpan.FromHours(1);

        public static DateOnly DateOf(DateTime utc) => DateOnly.FromDateTime(utc + Offset);

        public static DateTime StartOfDayUtc(DateOnly date) =>
            DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue) - Offset, DateTimeKind.Utc);
    }
}
