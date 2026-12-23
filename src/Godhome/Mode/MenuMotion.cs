using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Godhome;

/// <summary>只移动按钮内部的图文。布局、命中区域和原生焦点光标始终留在原位。</summary>
internal sealed class MenuMotion : MonoBehaviour
{
    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SystemParametersInfoW(uint action, uint param, out int value, uint flags);

    /// <summary>关闭系统动画时直接显示各部件的最终状态，沿用相同的输入和展示时机。</summary>
    private static bool ReduceMotion()
    {
        if (Application.platform != RuntimePlatform.WindowsPlayer)
        {
            return false;
        }
        try
        {
            const uint SpiGetClientAreaAnimation = 0x1042;
            return SystemParametersInfoW(SpiGetClientAreaAnimation, 0, out int enabled, 0) != 0 && enabled == 0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    private readonly List<Part> parts = new();
    internal bool Reduced { get; private set; }

    // 在面板未激活时登记。每次打开重新取布局，适应不同的纹章中心和确认文字高度。
    internal Part Add(RectTransform art, Vector2 from, float delay = 0f, float scale = 1f,
        GameObject? button = null, float emphasis = 0f, float initialAlpha = 0f)
    {
        var part = new Part(art, from, delay, scale, button, emphasis, initialAlpha);
        parts.Add(part);
        return part;
    }

    private void OnEnable()
    {
        Reduced = ReduceMotion();
        foreach (Part part in parts)
        {
            part.Begin(Reduced);
        }
    }

    private void LateUpdate()
    {
        var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        float now = Time.unscaledTime;
        foreach (Part part in parts)
        {
            part.Sample(now, selected);
        }
    }

    private void OnDisable()
    {
        foreach (Part part in parts)
        {
            part.Restore();
        }
    }

    internal sealed class Part
    {
        private readonly RectTransform art;
        private readonly Vector2 offset;
        private readonly float delay;
        private readonly float scale;
        private readonly GameObject? button;
        private readonly float emphasis;
        private readonly float initialAlpha;
        private readonly MenuMesh? mesh;
        private readonly CanvasGroup? column;
        private Vector2 origin;
        private float start;
        private float accent;
        private float strength;
        private bool reduced;
        private bool settled;

        internal float Focus { get; private set; }

        internal Part(RectTransform art, Vector2 offset, float delay, float scale, GameObject? button, float emphasis, float initialAlpha)
        {
            this.art = art;
            this.offset = offset;
            this.delay = delay;
            this.scale = scale;
            this.button = button;
            this.emphasis = emphasis;
            this.initialAlpha = initialAlpha;
            if (art.TryGetComponent<Graphic>(out _))
            {
                mesh = art.gameObject.AddComponent<MenuMesh>();
            }
            else
            {
                // 记录栏只有不可交互的文字，整列移动即可。
                column = art.gameObject.AddComponent<CanvasGroup>();
            }
        }

        internal void Begin(bool reduce)
        {
            reduced = reduce;
            origin = art.anchoredPosition;
            Focus = 0f;
            strength = 0f;
            Enter(delay);
        }

        internal void Enter(float wait = 0f)
        {
            start = Time.unscaledTime + wait;
            settled = false;
            Sample(Time.unscaledTime, null);
        }

        internal void Pulse(float amount, float wait = 0f)
        {
            if (!reduced)
            {
                accent = Time.unscaledTime + wait;
                strength = amount;
                settled = false;
            }
        }

        internal void Sample(float now, GameObject? selected)
        {
            float goal = button != null && selected == button ? 1f : 0f;
            if (settled && Focus == goal)
            {
                return;
            }
            Focus = reduced ? goal : Mathf.MoveTowards(Focus, goal, Time.unscaledDeltaTime * 8f);
            float t = reduced ? 1f : Mathf.Clamp01((now - start) / 0.24f);
            float remaining = 1f - t;
            float ease = remaining * remaining * remaining;
            float kick = 0f;
            if (strength != 0f && now >= accent)
            {
                float u = Mathf.Clamp01((now - accent) / 0.28f);
                kick = strength * (1f - u) * (1f - u) * Mathf.Cos(u * Mathf.PI * 2.4f);
                if (u == 1f)
                {
                    strength = 0f;
                }
            }
            float zoom = reduced ? 1f : 1f + (scale - 1f) * ease + emphasis * Mathf.SmoothStep(0f, 1f, Focus) + kick;
            Apply(offset * ease, zoom, 1f - (1f - initialAlpha) * remaining * remaining);
            settled = t == 1f && strength == 0f && Focus == goal;
        }

        private void Apply(Vector2 shift, float zoom, float alpha)
        {
            if (mesh != null)
            {
                mesh.Set(shift, zoom, alpha);
            }
            else if (column != null)
            {
                art.anchoredPosition = origin + shift;
                column.alpha = alpha;
            }
        }

        internal void Restore() => Apply(Vector2.zero, 1f, 1f);
    }
}

/// <summary>原生按钮使用子图文接收射线，光标也可能挂在文字下。只改变绘制的顶点，保留布局和命中范围。</summary>
internal sealed class MenuMesh : BaseMeshEffect
{
    private Vector3 offset;
    private float zoom = 1f;
    private float opacity = 1f;

    internal void Set(Vector2 shift, float scale, float alpha)
    {
        if (offset == (Vector3)shift && zoom == scale && opacity == alpha)
        {
            return;
        }
        offset = shift;
        zoom = scale;
        opacity = alpha;
        graphic.SetVerticesDirty();
    }

    public override void ModifyMesh(VertexHelper vertices)
    {
        int count = vertices.currentVertCount;
        if (!IsActive() || count == 0 || (offset == Vector3.zero && zoom == 1f && opacity == 1f))
        {
            return;
        }

        UIVertex v = default;
        Vector3 center = default;
        if (zoom != 1f)
        {
            // 纹章与其辉光的透明留白各不相同。缩放以各自实际网格中心为基准。
            vertices.PopulateUIVertex(ref v, 0);
            Vector3 min = v.position, max = v.position;
            for (int i = 1; i < count; i++)
            {
                vertices.PopulateUIVertex(ref v, i);
                min = Vector3.Min(min, v.position);
                max = Vector3.Max(max, v.position);
            }
            center = (max + min) * 0.5f;
        }
        for (int i = 0; i < count; i++)
        {
            vertices.PopulateUIVertex(ref v, i);
            v.position = center + (v.position - center) * zoom + offset;
            v.color.a = (byte)Mathf.RoundToInt(v.color.a * opacity);
            vertices.SetUIVertex(v, i);
        }
    }
}
