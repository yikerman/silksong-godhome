using System.Collections;
using UnityEngine;
using static Godhome.SanctumLayout;

namespace Godhome;

internal static class SummitSeal
{
    // 两道光从幕布的扣环绕向门心，另外两道从上方的门柱接入。
    private sealed class Strand
    {
        private const int Steps = 44;
        private readonly Mesh mesh;
        private readonly Color32[] ink;
        private readonly Color tone;
        private readonly SpriteRenderer? tip;
        private readonly Vector3 start;
        private readonly Vector3 finish;
        private readonly float bow;

        internal Strand(Transform root, PantheonDoor door, int index)
        {
            bool longArc = index < 2;
            float side = index % 2 == 0 ? -1f : 1f;
            start = longArc ? AtriumArchitecture.Clasp(door.X, door.Floor, side)
                : new Vector3(door.X + side * 3.37f * door.Size, door.EmblemY - 0.72f, 0.84f);
            finish = new Vector3(door.X, door.Floor + 3.26f * door.Size, 0.49f);
            bow = longArc ? 2.9f : -0.92f;
            tone = Sanctum.FindDoor(door.Def.Requires[index])?.Light ?? Gold(1f);
            var strand = new LoomDetail.Strip(Steps, 5);
            for (int k = 0; k <= Steps; k++)
            {
                float t = (float)k / Steps;
                Vector3 p = Point(t);
                Vector3 n = Vector2.Perpendicular(Point(t + 0.01f) - Point(t - 0.01f)).normalized;
                strand.Vertex(p - n * 0.18f, tone, 0.8f, 0f);
                strand.Vertex(p - n * 0.034f, tone, 1f);
                strand.Vertex(p, Color.white, 1f);
                strand.Vertex(p + n * 0.034f, tone, 1f);
                strand.Vertex(p + n * 0.18f, tone, 0.8f, 0f);
            }
            mesh = strand.Draw("Unbinding silk", root, Vector3.zero, 1).sharedMesh;
            ink = mesh.colors32;
            tip = VictoryMarks.Spark(root, start, tone, 2.6f);
            if (tip != null)
            {
                tip.sortingOrder = Sanctum.RefOrder + 2;
            }
        }

        private Vector3 Point(float t) => Vector3.LerpUnclamped(start, finish, t) - Vector3.up * (4f * bow * t * (1f - t));

        internal void Draw(float head)
        {
            for (int i = 0; i <= Steps; i++)
            {
                float d = head - (float)i / Steps;
                float strength = d < 0f ? 0f : Mathf.SmoothStep(1f, 0f, d / 0.65f);
                int k = i * 5;
                ink[k + 1].a = ink[k + 3].a = (byte)(strength * 168f);
                ink[k + 2].a = (byte)(strength * 255f);
            }
            mesh.colors32 = ink;
            if (tip != null)
            {
                tip.transform.position = Point(Mathf.Clamp01(head));
                tip.color = Color.Lerp(Color.clear, tone, Mathf.Min(head * 6f, (1.22f - head) * 5f));
            }
        }
    }

    internal static IEnumerator Open(PantheonDoor d)
    {
        SpriteRenderer cage = d.Cage!;
        Vector3 rest = cage.transform.position;
        Color bone = cage.color;
        var root = new GameObject("Unbinding");
        root.transform.SetParent(d.transform, false);
        try
        {
            var cords = new Strand[d.Def.Requires.Length];
            for (int i = 0; i < cords.Length; i++)
            {
                cords[i] = new Strand(root.transform, d, i);
            }
            float begin = Time.time;
            bool open = false;
            cage.gameObject.SetActive(true);
            SanctumAudio.PlayMark(d.transform.position);
            while (Time.time - begin < 1.19f && !d.Locked && ModeController.Instance?.State == LoomState.Lobby && !Sanctum.InteractionBlocked)
            {
                float t = Time.time - begin;
                for (int i = 0; i < cords.Length; i++)
                {
                    float delay = 0.25f * i / Mathf.Max(1, cords.Length - 1);
                    cords[i].Draw((t - delay) / (0.66f - delay));
                }
                if (!open && t >= 0.66f)
                {
                    open = true;
                    CameraFeedback.Shake(global::GlobalSettings.Camera.SmallShake, d);
                    SanctumAudio.Slide(d.transform.position, opening: true);
                    if (d.Panel != null)
                    {
                        d.StartCoroutine(VictoryMarks.Bloom(d.Panel, Gold(1f), 15f));
                    }
                }
                float u = Mathf.InverseLerp(0.66f, 1.19f, t);
                cage.transform.position = rest + Vector3.up * (u * u * 4f);
                cage.color = Color.Lerp(Color.Lerp(bone, Color.white, t * 1.5f), Color.clear, u);
                yield return null;
            }
        }
        finally
        {
            if (cage != null)
            {
                cage.transform.position = rest;
                cage.color = bone;
                cage.gameObject.SetActive(d.Locked);
            }
            Object.Destroy(root);
        }
    }
}
