using BepInEx.Unity.IL2CPP;
using Comfort.Common;
using EFT;
using SPTushonka.Common.Http;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using UnityEngine;

namespace ClassicMovement.OldAnimations;

/// <summary>
/// Publishes this client's animation set to the server and reads everyone else's back.
/// In a Fika raid that is how a client knows which body animator to give each remote player.
/// </summary>
internal static class AnimationSync
{
    private const string Route = "/ClassicMovement/SetPlayerAnimation";

    private static readonly object SyncLock = new();

    private static readonly Dictionary<string, bool> RemoteOldModes = new(StringComparer.Ordinal);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        // SPT's JsonUtil is case-sensitive, so the request keeps the property names
        // exactly as the server mod declares them. Responses are read case-insensitively.
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static bool _fikaChecked;
    private static bool _fikaPresent;
    private static bool _wasInRaid;
    private static bool _syncInFlight;
    private static bool _syncHasResult;
    private static Dictionary<string, bool> _syncResult;
    private static string _syncError;
    private static int _syncFailures;
    private static bool _syncDisabled;
    private static float _nextSyncTime;
    private static bool _loggedHttpUnavailable;

    public static bool FikaPresent
    {
        get
        {
            if (!_fikaChecked)
            {
                _fikaChecked = true;

                try
                {
                    _fikaPresent = IL2CPPChainloader.Instance.Plugins.ContainsKey("com.fika.core");
                }
                catch
                {
                    _fikaPresent = false;
                }

                if (_fikaPresent)
                {
                    Plugin.LogSource.LogInfo("[FikaSync] Fika detected; per-player animation sets enabled.");
                }
            }

            return _fikaPresent;
        }
    }

    public static bool GetRemoteOldMode(string profileId)
    {
        lock (SyncLock)
        {
            return RemoteOldModes.TryGetValue(profileId, out var old) && old;
        }
    }

    public static void ForcePublishSelfMode()
    {
        _nextSyncTime = 0f;
    }

    public static void Tick()
    {
        if (!FikaPresent || !Singleton<GameWorld>.Instantiated)
        {
            if (_wasInRaid)
            {
                _wasInRaid = false;
                ClearRemoteModes();
            }

            return;
        }

        if (!_wasInRaid)
        {
            _wasInRaid = true;
            _nextSyncTime = 0f;
        }

        ApplyPendingSyncResult();

        if (_syncDisabled || _syncInFlight || Time.realtimeSinceStartup < _nextSyncTime)
        {
            return;
        }

        var profileId = GetLocalProfileId();

        if (string.IsNullOrEmpty(profileId))
        {
            return;
        }

        var interval = Mathf.Clamp(Plugin.SyncIntervalSeconds?.Value ?? 60f, 5f, 300f);

        _nextSyncTime = Time.realtimeSinceStartup + interval;

        StartSyncRequest(profileId, AnimationModes.Enabled ? "old" : "vanilla");
    }

    private static void ClearRemoteModes()
    {
        lock (SyncLock)
        {
            RemoteOldModes.Clear();
            _syncHasResult = false;
            _syncResult = null;
            _syncError = null;
        }

        _syncFailures = 0;
        _syncDisabled = false;
    }

    private static void StartSyncRequest(string profileId, string mode)
    {
        lock (SyncLock)
        {
            if (_syncInFlight)
            {
                return;
            }

            _syncInFlight = true;
        }

        _ = System.Threading.Tasks.Task.Run(async () =>
        {
            Dictionary<string, bool> modes = null;
            string error = null;

            try
            {
                modes = await PublishAndFetchAsync(profileId, mode).ConfigureAwait(false);

                if (modes is null)
                {
                    error = "empty response";
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }

            lock (SyncLock)
            {
                _syncInFlight = false;
                _syncHasResult = true;
                _syncResult = modes;
                _syncError = error;
            }
        });
    }

    private static async System.Threading.Tasks.Task<Dictionary<string, bool>> PublishAndFetchAsync(string profileId, string mode)
    {
        var client = GetSptHttpClient();

        if (client is null)
        {
            throw new Exception("SPT HTTP client unavailable");
        }

        var payload = JsonSerializer.Serialize(new PlayerAnimationRequest
        {
            ProfileId = profileId,
            Mode = mode,
        }, JsonOptions);

        var response = await client
            .PostAsync(Route, Encoding.UTF8.GetBytes(payload))
            .ConfigureAwait(false);

        return ParsePlayers(Encoding.UTF8.GetString(response));
    }

    private static Dictionary<string, bool> ParsePlayers(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        var payload = JsonSerializer.Deserialize<PlayerAnimationsPayload>(json, JsonOptions);

        if (payload?.Players is null)
        {
            return null;
        }

        var modes = new Dictionary<string, bool>(StringComparer.Ordinal);

        foreach (var (profileId, mode) in payload.Players)
        {
            if (string.IsNullOrEmpty(profileId))
            {
                continue;
            }

            switch (mode?.Trim().ToLowerInvariant())
            {
                case "old":
                    modes[profileId] = true;
                    break;

                case "vanilla":
                    modes[profileId] = false;
                    break;
            }
        }

        return modes;
    }

    private static void ApplyPendingSyncResult()
    {
        Dictionary<string, bool> result;
        string error;

        lock (SyncLock)
        {
            if (!_syncHasResult)
            {
                return;
            }

            _syncHasResult = false;
            result = _syncResult;
            error = _syncError;
            _syncResult = null;
            _syncError = null;
        }

        if (result is null)
        {
            _syncFailures++;

            if (_syncFailures == 3)
            {
                Plugin.LogSource.LogWarning(
                    $"[FikaSync] Could not read the player animation sets ({error}). "
                    + "Make sure OldTarkovAnimationsServer is installed on the host's server.");
            }
            else if (_syncFailures >= 10)
            {
                _syncDisabled = true;
                Plugin.LogSource.LogWarning("[FikaSync] Player animation sync stopped for this session.");
            }

            return;
        }

        _syncFailures = 0;

        lock (SyncLock)
        {
            RemoteOldModes.Clear();

            foreach (var (profileId, old) in result)
            {
                RemoteOldModes[profileId] = old;
            }
        }

        if (!AnimationModes.Enabled)
        {
            return;
        }

        try
        {
            if (!Singleton<GameWorld>.Instantiated)
            {
                return;
            }

            foreach (var player in Singleton<GameWorld>.Instance.AllAlivePlayersList)
            {
                if (player is null || player.IsAI || player.IsYourPlayer)
                {
                    continue;
                }

                AnimationModes.Apply(player);
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning($"[FikaSync] Could not apply the synced animation sets: {ex.Message}");
        }
    }

    private static string GetLocalProfileId()
    {
        try
        {
            return Singleton<GameWorld>.Instantiated
                ? Singleton<GameWorld>.Instance.MainPlayer?.ProfileId
                : null;
        }
        catch
        {
            return null;
        }
    }

    private static Client GetSptHttpClient()
    {
        try
        {
            return RequestHandler.HttpClient;
        }
        catch (Exception ex)
        {
            if (!_loggedHttpUnavailable)
            {
                _loggedHttpUnavailable = true;
                Plugin.LogSource.LogWarning($"[FikaSync] SPT HTTP client unavailable, animation sync disabled: {ex.Message}");
            }

            return null;
        }
    }

    private sealed class PlayerAnimationRequest
    {
        public string ProfileId { get; set; }

        public string Mode { get; set; }
    }

    private sealed class PlayerAnimationsPayload
    {
        public Dictionary<string, string> Players { get; set; }
    }
}
