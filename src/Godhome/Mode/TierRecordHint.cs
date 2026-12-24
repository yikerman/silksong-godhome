using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Godhome;

internal readonly struct TierScore
{
    internal int Wins { get; }
    internal string? Best { get; }
    internal bool Cleared => Wins > 0;

    internal TierScore(BossRecord? record, int tier)
    {
        Wins = record?.ClearsAt(tier) ?? 0;
        float seconds = record?.BestAt(tier) ?? -1f;
        Best = Wins > 0 && seconds >= 0f && !float.IsInfinity(seconds) ? L.Time(seconds) : null;
    }

    internal string Summary => !Cleared ? "" : Best == null
        ? L.F("REC_WINS", Wins)
        : L.F("REC_CLEARED", Wins, Best);
}

/// <summary>战绩属于当前对手（含变体），不属于雕像。仅在打开面板时读取，不为未挑战的对手建记录。</summary>
internal sealed class TierRecordHint : MonoBehaviour, ISelectHandler, IDeselectHandler
{
    internal static Color Accent(int tier) => tier switch
    {
        0 => new Color(1f, 1f, 0.95f),
        1 => new Color(1f, 0.83f, 0.49f),
        _ => new Color(1f, 0.53f, 0.46f),
    };

    private Text label = null!;
    private MenuMotion.Part motion = null!;
    private string focused = "";

    internal static string[] Read(BossDef boss)
    {
        GodhomePlugin.Instance.Records.Bosses.TryGetValue(boss.Id, out BossRecord? record);
        return new[] { new TierScore(record, 0).Summary, new TierScore(record, 1).Summary, new TierScore(record, 2).Summary };
    }

    internal static void Bind(MenuSelectable button, Text target, string record, MenuMotion.Part motion)
    {
        if (!button.TryGetComponent(out TierRecordHint hint))
        {
            hint = button.gameObject.AddComponent<TierRecordHint>();
        }
        hint.label = target;
        hint.motion = motion;
        hint.focused = record;
    }

    public void OnSelect(BaseEventData eventData)
    {
        label.text = focused;
        motion.Enter();
    }

    public void OnDeselect(BaseEventData eventData) => label.text = "";
}
