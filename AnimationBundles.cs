using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ClassicMovement.OldAnimations;

/// <summary>
/// Loads the old animation set that ships next to the plugin in <c>bundles/</c>.
/// </summary>
internal static class AnimationBundles
{
    public const string ControllerKey = "assets/content/characters/controllers/player_anim_controller.bundle";

    public const string CharacterAnimationsKey = "assets/content/characters/animations/character_animations.bundle";

    public const string SimpleCharacterAnimationsKey = "assets/content/characters/animations/simple_character_animations.bundle";

    public const string SpiritCharacterAnimationsKey = "assets/content/characters/animations/spirit_character_animations.bundle";

    private static readonly string[] RequiredKeys =
    [
        ControllerKey,
        CharacterAnimationsKey,
    ];

    private static readonly string[] OptionalKeys =
    [
        SimpleCharacterAnimationsKey,
        SpiritCharacterAnimationsKey,
    ];

    private static readonly Dictionary<string, string> BundlePaths = new(StringComparer.OrdinalIgnoreCase);

    // Unity unloads the assets of a bundle that nothing references, and the controller
    // references clips that live in the other bundles. Keeping the arrays alive keeps
    // those clips loaded.
    private static Object[] _characterClips;
    private static Object[] _simpleClips;
    private static Object[] _spiritClips;

    public static RuntimeAnimatorController OldController { get; private set; }

    public static bool Loaded => OldController != null;

    public static void Load(string pluginDirectory)
    {
        var root = Path.Combine(pluginDirectory, "bundles");

        BundlePaths.Clear();

        foreach (var key in RequiredKeys)
        {
            AddBundlePath(root, key, required: true);
        }

        foreach (var key in OptionalKeys)
        {
            AddBundlePath(root, key, required: false);
        }

        AssetBundle controllerBundle = null;

        try
        {
            if (!BundlePaths.TryGetValue(CharacterAnimationsKey, out var clipsPath)
                || !BundlePaths.TryGetValue(ControllerKey, out var controllerPath)
                || !File.Exists(clipsPath)
                || !File.Exists(controllerPath))
            {
                Plugin.LogSource.LogError("Old animation bundles are missing; the old animation set stays off.");
                return;
            }

            _characterClips = LoadClips(clipsPath, "character animations");

            if (BundlePaths.TryGetValue(SimpleCharacterAnimationsKey, out var simplePath))
            {
                _simpleClips = LoadClips(simplePath, "simple character animations");
            }

            if (BundlePaths.TryGetValue(SpiritCharacterAnimationsKey, out var spiritPath))
            {
                _spiritClips = LoadClips(spiritPath, "spirit character animations");
            }

            controllerBundle = AssetBundle.LoadFromFile(controllerPath);

            if (controllerBundle == null)
            {
                Plugin.LogSource.LogError($"Could not load the old animation controller bundle: {controllerPath}");
                return;
            }

            foreach (var asset in controllerBundle.LoadAllAssets(typeof(RuntimeAnimatorController)))
            {
                if (asset != null && string.Equals(asset.name, "Player_anim_controller", StringComparison.OrdinalIgnoreCase))
                {
                    OldController = asset.TryCast<RuntimeAnimatorController>();
                    break;
                }
            }

            if (OldController == null)
            {
                Plugin.LogSource.LogError($"Player_anim_controller was not found in {controllerPath}");
                return;
            }

            Plugin.LogSource.LogInfo("Loaded the old animation controller and clips into memory.");
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Failed to load the old animation set: {ex}");
        }
        finally
        {
            // The assets are referenced by the controller now, so the bundle headers can go.
            try
            {
                controllerBundle?.Unload(false);
            }
            catch (Exception ex)
            {
                Plugin.LogSource.LogWarning($"Could not release the old animation bundle headers: {ex.Message}");
            }
        }
    }

    private static Object[] LoadClips(string path, string label)
    {
        var bundle = AssetBundle.LoadFromFile(path);

        if (bundle == null)
        {
            Plugin.LogSource.LogWarning($"Could not load the {label} bundle: {path}");
            return null;
        }

        var clips = bundle.LoadAllAssets(typeof(AnimationClip));

        Plugin.LogSource.LogInfo($"Loaded {clips?.Length ?? 0} {label} clips.");

        bundle.Unload(false);

        return clips;
    }

    private static void AddBundlePath(string root, string key, bool required)
    {
        var path = Path.Combine(root, key.Replace('/', Path.DirectorySeparatorChar));

        if (File.Exists(path))
        {
            BundlePaths[key] = path;
            return;
        }

        if (required)
        {
            Plugin.LogSource.LogError($"Missing required old animation bundle: {path}");
        }
        else
        {
            Plugin.LogSource.LogWarning($"Optional old animation bundle not found: {path}");
        }
    }
}
