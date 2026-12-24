using System;
using UnityEngine;

namespace ClassicMovement.OldAnimations;

/// <summary>
/// Ticks the Fika animation sync. A BasePlugin is not a Unity component, so the
/// plugin adds this small MonoBehaviour to get an Update loop.
/// </summary>
public class SyncBehaviour : MonoBehaviour
{
    private const float TickInterval = 0.35f;

    private float _nextTick;

    public SyncBehaviour(IntPtr pointer)
        : base(pointer)
    {
    }

    private void Update()
    {
        var now = Time.realtimeSinceStartup;

        if (now < _nextTick)
        {
            return;
        }

        _nextTick = now + TickInterval;

        try
        {
            AnimationModes.EnsureLocalPlayerController();
            HandsReequip.Tick();
            AnimationSync.Tick();
            WeaponPoseSync.Tick();
            MovementDiagnostics.Tick();
        }
        catch (Exception ex)
        {
            ModLog.Warning($"[FikaSync] Tick failed: {ex.Message}");
        }
    }
}
