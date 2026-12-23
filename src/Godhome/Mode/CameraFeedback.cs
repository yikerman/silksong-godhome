using System;
using UnityEngine;

namespace Godhome;

internal static class CameraFeedback
{
    // 原生管理器叠加镜头偏移并应用减弱档。不要写镜头位置，也不要触发停帧或场景受力。
    internal static void Shake(CameraShakeProfile profile, UnityEngine.Object source, bool vibrate = false)
    {
        // 手柄和屏幕由两个独立的游戏设置控制，关闭震屏后仍让原生管理器处理手柄反馈。
        if (profile == null || (!vibrate && CameraShakeManager.ShakeSetting == CameraShakeManager.ShakeSettings.Off))
        {
            return;
        }
        try
        {
            var camera = global::GlobalSettings.Camera.MainCameraShakeManager;
            if (camera != null)
            {
                camera.DoShake(profile, source, doFreeze: false, vibrate: vibrate, sendWorldForce: false);
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] Camera shake failed: {e.Message}");
        }
    }
}
