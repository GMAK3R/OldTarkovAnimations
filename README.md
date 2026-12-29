# Old Tarkov Animations

Old Tarkov Movement animations addon for SPT 5.0 (client plugin + animation bundles).

This is the addon to [Classic Movement](https://github.com/TheBoogle/ClassicMovement). It does not replace it: Classic Movement keeps the old movement states and this addon puts the 2020-era body animator controller (and its clips) on top.

## What it does

* Loads the old animation bundles from `BepInEx/plugins/ClassicMovement/bundles/` and swaps the body animator controller of the player.
* In a Fika raid, publishes the animation set your client uses to the server and reads the other players' sets back, so every player sees the right animations on everyone else. This is what the bundled server half (`SPT_Runtime/user/mods/OldTarkovAnimationsServer`) is for.
* Turns off `UseBodyFastAnimator` and `UseSpiritPlayer` while the old set is active, because a fast animator graph cannot be swapped at runtime.
* Restores the pre-12.12 recoil while the old set is active: the 12.10 up/back ratios with the 1.864 first-shot boost. With `NostalgiaMode` off the vanilla recoil runs untouched.
* Restores the old quick throw: the priority list also reads grenades from the backpack, tactical vest, pockets and secure container, the quick-slot HUD follows that list when grenades are picked up or dropped, and flashbangs use the 4.1 throw offset. Off = the vanilla handlers.
* Brings back the 4.1 quick throw key: press **G** to throw the top priority grenade (backpack included) without switching weapons. Same key the 4.1 addon used. The last weapon comes back the moment the grenade leaves the hand.
* Throws go where you aim: with the old set on, the spawn point and the throw direction are taken from the camera axis instead of the leaned hand bone, so leaning no longer throws the grenade off to the side.

`NostalgiaMode` applies immediately whenever you are not in a raid (menu, lobby, loading). During a raid the animation set is already chosen, so a change there is logged and applies next raid. Remote players still follow the Fika sync.

With `NostalgiaMode` off the addon is inert for your character: it does not touch `UseBodyFastAnimator` or `UseSpiritPlayer`, does not replace the controller the game creates, and none of the recoil, grenade or quick throw patches run. Only co-op players who report the old set still get it applied on their own character.

The movement itself still comes from Classic Movement. Set `NoInertia` to `true` in `SPT_Runtime/user/mods/ClassicMovementServer/Config/settings.jsonc`; the old animations are made for the old movement states.

## Requirements

* SPT 5.0.x
* Classic Movement 2.0.0 or newer (hard dependency, `com.boogle.classicmovement`)
* Fika 3.0.0 for co-op (optional)
* The server half of the addon for Fika sync ships in the same zip (`SPT_Runtime/user/mods/OldTarkovAnimationsServer`).

## Installation

Extract the release zip into the SPT install root. The plugin lives next to Classic Movement and finds its bundles relative to itself:

```
BepInEx/plugins/ClassicMovement/ClassicMovementOldAnimations.dll
BepInEx/plugins/ClassicMovement/bundles/assets/content/characters/animations/*.bundle
BepInEx/plugins/ClassicMovement/bundles/assets/content/characters/controllers/*.bundle
SPT_Runtime/user/mods/OldTarkovAnimationsServer/OldTarkovAnimationsServer.dll
```

The bundles are the same ones the 4.1.6 release ships. They are 2018.4 asset bundles; if Unity 6 refuses to load them, rebuild them with Unity `6000.5.7f1` (the `unity6` branch of the WTT SDK is a ready project).

## Configuration

`BepInEx/config/com.boogle.classicmovement.oldanimations.cfg`

| Setting | Default | What it does |
| --- | --- | --- |
| `General/NostalgiaMode` | `false` | Use the old animation set for your character. Applies immediately out of raid; changing it in raid takes effect next raid. |
| `Fika/SyncIntervalSeconds` | `60` | How often a client publishes its animation set and reads the others'. |
| `Debug/DiagnosticsLog` | `true` | Every line this addon writes, controller swaps and sync included, is gated by this. |

`NostalgiaMode` can be flipped in game with Configuration Manager as soon as you are out of a raid; no game restart is needed. Flipping it during a raid leaves the current raid on the set it started with.

Builds before 6.8.0 also wrote a `[Sprint pose]` section. It no longer does anything and is removed from the config file on load.

## Troubleshooting

* **The character cannot move with the old animation set on.** Fixed in 6.0.3: the addon no longer writes the controller's default layer weights back. Both controllers serialize the Base Layer (layer 0) with weight 0 and the game raises it to 1 during player init; resetting it muted the base layer, which froze the body and killed root motion. 6.0.2 logs a `[MoveDiag]` line once per second for the first three minutes of a raid (turn it off with `Debug/DiagnosticsLog`). It prints the movement context type, controller and layer count, current animator state, current movement state, input direction, distance moved, root-motion delta and the main animator parameters — enough to tell an animator that never leaves idle from a root-motion problem.
* **The character cannot move with the old animation set on (old text).** The movement states have to be rebuilt from the swapped animator's state behaviours (the 4.1 addon did this too). 6.0.1 rebuilds them on spawn and after any controller change; if that fails, it reverts the local player to the vanilla controller instead of leaving them stuck. Check `BepInEx/LogOutput.log` for `[NostalgiaMode]` lines.
* **`Could not rebuild the movement states from the old animator`.** The 2018 animation bundles did not bind on Unity 6. Rebuild them with Unity `6000.5.7f1`; until then the addon falls back to vanilla animations for that raid.
* **Recoil or quick throw looks vanilla with the old set on.** Both follow `NostalgiaMode`; check the `[NostalgiaMode] ENABLED` line in the log. If the recoil patch failed to bind, the log has `Recoil patch failed`.
* **Quick throw does nothing.** It runs only with `NostalgiaMode` on, while you are alive, standing still (not sprinting), not already throwing, and it needs a grenade in the pockets, rig, secure container or backpack. Press `G`. Failures log `[Grenade] ...` lines when `Debug/DiagnosticsLog` is on.
* **The gun is left unequipped after a quick throw.** Fixed in 6.7.1: the last weapon is restored from the throw's own used callback, the moment the grenade leaves the hand, exactly like the 4.1 addon. Re-equipping after the throw controller had already ended was too late and left empty hands.
* **The grenade flies off to the side while leaning.** Fixed in 6.7.1: the lateral component of both the spawn position and the throw direction is removed, so the grenade leaves along the camera axis, on the crosshair.
* **Vanilla animations look different with the toggle off.** Fixed in 6.8.1: the addon used to force the classic animator path (no spirit player, no fast body animator) whenever Fika was installed, and it wrote a cached vanilla controller over the one the game created. Nothing of that happens with the toggle off now.
* **The weapon looks wrong after changing `NostalgiaMode`.** That only happens when the toggle was changed inside a raid, which is deliberately ignored. Change it out of raid; the current raid keeps the set it started with.
* **Co-op players still look vanilla.** The other clients need this addon and the sync server. The client publishes every `Fika/SyncIntervalSeconds` (60 s by default).

## Building

You need the .NET 10 SDK. The game assemblies come from NuGet.

```
dotnet build OldTarkovAnimations.csproj -c Release
```

The packages come from the SP-Tushonka feed (`nuget.sp-tushonka.com`); the `nuget.config` in this repo already points at it.
