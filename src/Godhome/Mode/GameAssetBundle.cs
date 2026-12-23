using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;

namespace Godhome;

/// <summary>
/// [Godhome] 在游戏的 Addressables 目录里按名字找一个资源包（不带任何资源文件，只是找到游戏自己的包来借）。
/// 原来是 SanctumAudio 里找拉杆音效包的 Locate；0.10.8（PR #2）温泉长椅的风灵谣光效、音效（SylphsongEffects）也要找包，
/// 抽成共用的。找到包以后怎么取里面的东西、什么时候还，由调用方管。
/// </summary>
internal static class GameAssetBundle
{
    /// <summary>
    /// 找名字是 group 的资源包（例如 sfxstatic_assets_areabone）。目录里的键可能带路径，包名后面可能带 32 位内容哈希
    /// （group_&lt;hash&gt;.bundle），两种都认。找不到、目录扫描出错返回 null（出错记警告）。
    /// </summary>
    internal static IResourceLocation? Find(string group)
    {
        var bundleKey = new Regex("^" + Regex.Escape(group) + @"(_[0-9a-f]{32})?\.bundle$", RegexOptions.IgnoreCase);
        try
        {
            foreach (IResourceLocator locator in Addressables.ResourceLocators)
            {
                foreach (object key in locator.Keys)
                {
                    if (key is not string k || k.IndexOf(group, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }
                    string leaf = k.Substring(Math.Max(k.LastIndexOf('/'), k.LastIndexOf('\\')) + 1);
                    if (!bundleKey.IsMatch(leaf))
                    {
                        continue;
                    }
                    if (!locator.Locate(k, typeof(IAssetBundleResource), out IList<IResourceLocation> locs) || locs == null)
                    {
                        continue;
                    }
                    IResourceLocation? bl = locs.FirstOrDefault(l => l != null && typeof(IAssetBundleResource).IsAssignableFrom(l.ResourceType));
                    if (bl != null)
                    {
                        return bl;
                    }
                }
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 查找资源包失败 / bundle lookup failed for {group}: {e.Message}");
        }
        return null;
    }

    internal static AsyncOperationHandle<T> Borrow<T>(string group, string path, params string[] dependencies) where T : UnityEngine.Object
    {
        try
        {
            var bundle = GameAssetBundle.Find(group);
            var provider = Addressables.ResourceManager.ResourceProviders.OfType<BundledAssetProvider>().FirstOrDefault();
            if (bundle != null && provider != null)
            {
                var bundles = new List<IResourceLocation> { bundle };
                foreach (string dependency in dependencies)
                {
                    if (GameAssetBundle.Find(dependency) is { } location)
                    {
                        bundles.Add(location);
                    }
                }
                var asset = new ResourceLocationBase(path, path, provider.ProviderId, typeof(T), bundles.ToArray());
                return Addressables.ResourceManager.ProvideResource<T>(asset);
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 游戏资源加载失败 / game asset {path}: {e.Message}");
        }
        return default;
    }

    internal static void SafeRelease<T>(AsyncOperationHandle<T> handle)
    {
        if (!handle.IsValid())
        {
            return;
        }
        if (handle.IsDone)
        {
            Addressables.Release(handle);
        }
        else
        {
            handle.Completed += op =>
            {
                if (op.IsValid())
                {
                    Addressables.Release(op);
                }
            };
        }
    }
}
