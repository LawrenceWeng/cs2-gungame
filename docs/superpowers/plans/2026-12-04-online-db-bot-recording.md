# GG2 OnlineDB Bot Recording Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use `superpowers:executing-plans` to implement this plan task by task. Steps use checkbox (`- [ ]`) syntax for tracking. Keep all changes in the existing `GG2` repository on `main` and preserve the modified `GunGameAPI` submodule.

**Goal:** Add an opt-in `OnlineDB` setting that writes live bots to `realtime_stats` with a `[ggbot] ` nickname prefix, while keeping the default off and leaving human rows unchanged.

**Architecture:** Keep the feature inside GG2's existing `OnlineDB` path. Give `OnlineDB` its own derived configuration type with a default-false setting, use one deterministic non-zero database ID resolver for bot writes and deletes, and gate bot writes both at the event path and at the persistence boundary. Do not change the Telegram bot, PHP site, or database schema.

**Tech Stack:** C# / .NET 10, `System.Text.Json`, existing `MySqlConnector`; no new package.

**Spec:** User-approved decision in this thread: option 2; `realtime_stats` belongs to one server. Bots must be opt-in and identifiable by `[ggbot]` in the stored nickname.

## Global Constraints

- Record bots only through `OnlineDB`; default `RecordBots` to `false` for new configuration and when an existing file omits the setting.
- Store the `[ggbot] ` marker only in the online database nickname; do not alter the in-game bot name or human rows.
- Use the same non-zero bot ID for upsert and disconnect cleanup; never let bot cleanup target the map row with `id = 0`.
- Do not change StatsDB, the Telegram bot, the PHP site, or the database schema.
- Preserve the existing modified `GunGameAPI` submodule and distinguish it from this task's changes.
- Review the affected dependency chain before implementation; add or update no dependency unless current official compatibility and security evidence justifies it.

## Review Focus

- Existing `gungame-db.json` files omit the new flag: deserialisation must leave bot recording disabled.
- Bots have `SavedSteamID == 0`: their database key must be non-zero, stable for the same slot, distinct for different slots, and unable to collide with a human ID; reject a human ID if it falls in the reserved range.
- Bot disconnect cleanup must delete only the bot key and preserve the map row at ID zero.
- With the option disabled, team and level events must not insert or update bot rows.
- Human IDs, nicknames, teams, and level updates must remain unchanged with either flag value.

---

### Task 1: Define and test bot online identity

**Files:**
- Create: `OnlinePlayerIdentity.cs`
- Create: `tests/OnlinePlayerIdentity.Tests/OnlinePlayerIdentity.Tests.csproj`
- Create: `tests/OnlinePlayerIdentity.Tests/Program.cs`

**Interfaces:**
- Produce `public static OnlinePlayerIdentity.ShouldRecord(bool isBot, bool recordBots) -> bool`.
- Produce `public static OnlinePlayerIdentity.GetDatabaseId(bool isBot, ulong savedSteamId, int slot) -> ulong`; reject a zero human ID, a human ID in the reserved bot range, and a negative bot slot.
- Produce `public static OnlinePlayerIdentity.GetStoredNickname(bool isBot, string playerName) -> string`.
- The test project references `../../GG2.csproj` so its checks exercise the production identity helper and configuration models.
- Before implementation, confirm that `id` can store the reserved values and has the existing unique key used by `ON DUPLICATE KEY UPDATE`. Reserve positive IDs beginning at `9_000_000_000_000_000_000UL`, plus the non-negative player slot. This range stays below `long.MaxValue` for valid CS2 slots. If the current schema cannot store these values, stop and return for approval rather than changing the schema.
- Schema preflight supplied by the user: `id` is signed `BIGINT(20) NOT NULL` with a single-column `PRIMARY` key. The proposed bot IDs through slot 64 fit below the signed `BIGINT` maximum.

- [x] Add these failing checks: `HumanIdentity` keeps SteamID `76561198000000000` and name `Human` unchanged; `BotPolicy` returns false for `(isBot: true, recordBots: false)` and true for `(true, true)`; `BotIds` maps slot 3 to `9000000000000000003`, maps slot 4 to a different non-zero ID, and rejects a negative slot; `BotNickname` returns `[ggbot] Bot` for a bot and `Human` for a human; `InvalidHumanIds` rejects zero and the first reserved bot ID.
- [x] Obtain the output of the read-only commands `SHOW COLUMNS FROM realtime_stats LIKE 'id';` and `SHOW INDEX FROM realtime_stats WHERE Column_name = 'id';`; the supplied results confirm the column can store the reserved IDs and `id` has a single-column primary index.
- [x] Run `dotnet run --project tests/OnlinePlayerIdentity.Tests/OnlinePlayerIdentity.Tests.csproj`; RED was the expected `CS0103` for the missing `OnlinePlayerIdentity` type.
- [x] Implement the three pure identity methods in `OnlinePlayerIdentity.cs`, using the reserved positive ID range above.
- [x] Re-run the test project; GREEN: `Passed 13 online identity checks.`

### Task 2: Add the opt-in OnlineDB configuration

**Files:**
- Modify: `gungame_models.cs:24-44`
- Modify: `gg2.cs:111,131-143`
- Modify: `tests/OnlinePlayerIdentity.Tests/Program.cs`

**Interfaces:**
- Add `OnlineDBConfig : DBConfig` and its `RecordBots` property, default `false`, with JSON name `RecordBots`.
- Change `DatabaseSettings.OnlineDB` and the corresponding local variable/default object to `OnlineDBConfig`.
- Emit `RecordBots: false` only in newly generated `OnlineDB` configuration. Keep `StatsDB` as plain `DBConfig` so the setting does not appear in or affect its configuration.

- [x] Add these failing JSON checks: `LegacyOnlineConfig` deserialises `{"OnlineDB":{}}` with `RecordBots == false`; `GeneratedOnlineConfig` serialises `RecordBots: false` inside `OnlineDB` and omits it from `StatsDB`.
- [x] Run `dotnet run --project tests/OnlinePlayerIdentity.Tests/OnlinePlayerIdentity.Tests.csproj`; RED was the expected missing `DBConfig.RecordBots` / `OnlineDBConfig` compile errors.
- [x] Add `OnlineDBConfig` and change the `OnlineDB` model/variable types without changing the shared `DBConfig` used by `StatsDB`.
- [x] Add the explicit `RecordBots: false` value to the generated `OnlineDB` default configuration.
- [x] Run the focused JSON checks; GREEN: `Passed 16 online identity checks.`, including legacy default `false` and generated-field placement.

### Task 3: Persist bots safely in OnlineDB

**Files:**
- Modify: `gungame_online.cs:72-155`
- Modify: `gg2.cs:1251-1271`
- Modify: `gg2.cs:2381-2461`
- Modify: `gg2.cs:4353-4364`

**Interfaces:**
- `OnlineManager` consumes `OnlineDBConfig`. `SavePlayerData` must reject bots when `config.RecordBots` is false; when enabled, use `OnlinePlayerIdentity` for ID and stored nickname.
- `OnlineManager.RemovePlayerData` must use the same resolved ID for bots, regardless of the current opt-in value, so a row left from a previous enabled run can be cleaned up; retain the human SteamID path.
- The team-change handler must call the existing OnlineDB save path for bots only when the opt-in flag is enabled; human handling must remain unchanged.
- Level changes must use the same central gate and identity resolver. Keep map-row creation unchanged.

- [x] Update the bot team-change path to save enabled bots without emitting the existing missing-SteamID error for expected bot IDs.
- [x] Update save and removal paths to use the shared identity resolver and to avoid deleting ID zero for bots.
- [x] Preserve HTML encoding after constructing the stored nickname and preserve the existing team and level fields.
- [x] Review all `SavePlayerData` and `RemovePlayerData` call sites to confirm joins/team changes, level changes, and disconnects use the intended paths.
- [x] Verify by code inspection that the bot disconnect `DELETE` binds the exact ID returned by `OnlinePlayerIdentity.GetDatabaseId` and can therefore never bind the map ID `0`; do not claim live database verification.

### Task 4: Verify compatibility and build

**Files:**
- No additional files unless a focused test exposes a missing case.

- [x] Review the affected dependency chain and audit: `MySqlConnector` resolves to `3.0.0`, which is the latest official release; its release is signed and verified, and the TLS password-disclosure advisory is fixed in `2.6.1`, so `3.0.0` is beyond the affected range ([release](https://github.com/mysql-net/MySqlConnector/releases), [advisory](https://github.com/mysql-net/MySqlConnector/security/advisories/GHSA-473q-m89c-ghf8)). `CounterStrikeSharp.API 1.0.381` is also the current stable release ([release](https://github.com/roflmuffin/CounterStrikeSharp/releases)). NuGet's vulnerability audit reported no vulnerable packages. Keep package versions unchanged.
- [x] Build with the installed .NET SDK `10.0.300` and runtime `10.0.8`, and report that validation used this toolchain. The official .NET 10 LTS latest patch is `10.0.15` with SDK `10.0.404`; do not change the machine-wide toolchain without explicit approval. Ask for approval before any later SDK/runtime update ([support policy](https://dotnet.microsoft.com/en-us/platform/support/policy), [downloads](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)).
- [x] Run `dotnet run --project tests/OnlinePlayerIdentity.Tests/OnlinePlayerIdentity.Tests.csproj` and confirm all checks pass.
- [x] Run `dotnet build GG2.csproj -c Release` and confirm the plugin builds.
- [x] Inspect the final diff and verify it contains only the scoped GG2 changes and the plan/test files; distinguish and preserve the pre-existing `GunGameAPI` submodule modification.
- [x] Report build/test results separately from any runtime or database verification, which this local build cannot prove.
