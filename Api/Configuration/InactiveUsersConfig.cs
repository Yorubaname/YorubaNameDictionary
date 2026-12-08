namespace Api.Configuration
{
    public record InactiveUsersConfig
    {
        /// <summary>
        /// Days without activity in a dashboard after which a non-admin user is disabled there.
        /// Zero or less turns the automatic disabling off.
        /// </summary>
        public int DisableAfterDays { get; init; } = 14;
    }
}
