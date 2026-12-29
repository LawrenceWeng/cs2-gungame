using System.Text.Json;
using GunGame.Models;
using GunGame.Online;

var checks = 0;

void Expect(bool condition, string scenario)
{
    if (!condition)
        throw new InvalidOperationException($"{scenario}: expected behaviour was not met.");

    checks++;
}

void ExpectThrows<TException>(Action action, string scenario) where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        checks++;
        return;
    }

    throw new InvalidOperationException($"{scenario}: expected {typeof(TException).Name}.");
}

const ulong humanSteamId = 76561198000000000UL;

Expect(OnlinePlayerIdentity.GetDatabaseId(false, humanSteamId, 3) == humanSteamId, "HumanIdentity");
Expect(OnlinePlayerIdentity.ShouldRecord(false, false), "HumanPolicyWhenDisabled");
Expect(OnlinePlayerIdentity.ShouldRecord(false, true), "HumanPolicyWhenEnabled");
Expect(!OnlinePlayerIdentity.ShouldRecord(true, false), "BotPolicyWhenDisabled");
Expect(OnlinePlayerIdentity.ShouldRecord(true, true), "BotPolicyWhenEnabled");
Expect(OnlinePlayerIdentity.GetDatabaseId(true, 0, 3) == 9000000000000000003UL, "BotIdForSlotThree");
Expect(OnlinePlayerIdentity.GetDatabaseId(true, 0, 4) == 9000000000000000004UL, "BotIdForSlotFour");
Expect(OnlinePlayerIdentity.GetDatabaseId(true, 0, 3) != OnlinePlayerIdentity.GetDatabaseId(true, 0, 4), "BotIdsAreDistinct");
ExpectThrows<ArgumentOutOfRangeException>(() => OnlinePlayerIdentity.GetDatabaseId(true, 0, -1), "NegativeBotSlot");
ExpectThrows<ArgumentOutOfRangeException>(() => OnlinePlayerIdentity.GetDatabaseId(false, 0, 3), "ZeroHumanId");
ExpectThrows<ArgumentOutOfRangeException>(() => OnlinePlayerIdentity.GetDatabaseId(false, 9000000000000000000UL, 3), "HumanIdInReservedRange");
Expect(OnlinePlayerIdentity.GetStoredNickname(true, "Bot") == "[ggbot] Bot", "BotNickname");
Expect(OnlinePlayerIdentity.GetStoredNickname(false, "Human") == "Human", "HumanNickname");

var legacyConfig = JsonSerializer.Deserialize<DatabaseSettings>("{\"OnlineDB\":{}}")!;
Expect(legacyConfig.OnlineDB?.RecordBots == false, "LegacyOnlineConfig");

var generatedDefaults = new DatabaseSettings
{
    StatsDB = new DBConfig(),
    OnlineDB = new OnlineDBConfig()
};
using var generatedJson = JsonDocument.Parse(JsonSerializer.Serialize(generatedDefaults));
var generatedOnlineDb = generatedJson.RootElement.GetProperty("OnlineDB");
var generatedStatsDb = generatedJson.RootElement.GetProperty("StatsDB");
Expect(generatedOnlineDb.GetProperty("RecordBots").GetBoolean() == false, "GeneratedOnlineConfig");
Expect(!generatedStatsDb.TryGetProperty("RecordBots", out _), "StatsDbDoesNotContainRecordBots");

Console.WriteLine($"Passed {checks} online identity checks.");
