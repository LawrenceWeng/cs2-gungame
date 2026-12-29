namespace GunGame.Online
{
    public static class OnlinePlayerIdentity
    {
        private const ulong BotIdBase = 9_000_000_000_000_000_000UL;

        public static bool ShouldRecord(bool isBot, bool recordBots)
        {
            return !isBot || recordBots;
        }

        public static ulong GetDatabaseId(bool isBot, ulong savedSteamId, int slot)
        {
            if (isBot)
            {
                if (slot < 0)
                    throw new ArgumentOutOfRangeException(nameof(slot));

                return BotIdBase + (ulong)slot;
            }

            if (savedSteamId == 0 || savedSteamId >= BotIdBase)
                throw new ArgumentOutOfRangeException(nameof(savedSteamId));

            return savedSteamId;
        }

        public static string GetStoredNickname(bool isBot, string playerName)
        {
            return isBot ? $"[ggbot] {playerName}" : playerName;
        }
    }
}
