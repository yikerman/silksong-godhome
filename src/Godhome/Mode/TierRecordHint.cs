using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Godhome;

/// <summary>战绩属于当前对手（含变体），不属于雕像。仅在打开面板时读取，不为未挑战的对手建记录。</summary>
internal sealed class TierRecordHint : MonoBehaviour, ISelectHandler, IDeselectHandler
{
    private Text label = null!;
    private string idle = "";
    private string focused = "";

    internal static string[] Read(BossDef boss)
    {
        GodhomePlugin.Instance.Records.Bosses.TryGetValue(boss.Id, out BossRecord? record);
        return new[] { Format(record, 0), Format(record, 1), Format(record, 2) };
    }

    private static string Format(BossRecord? record, int tier)
    {
        if (record == null)
        {
            return "";
        }
        int wins = record.ClearsAt(tier);
        if (wins == 0)
        {
            return "";
        }
        float best = record.BestAt(tier);
        return best >= 0 && !float.IsInfinity(best)
            ? L.F("REC_CLEARED", wins, L.Time(best))
            : L.F("REC_WINS", wins);
    }

    internal static void Bind(MenuSelectable button, Text target, string record, string prefix = "")
    {
        if (!button.TryGetComponent(out TierRecordHint hint))
        {
            hint = button.gameObject.AddComponent<TierRecordHint>();
        }
        hint.label = target;
        hint.idle = prefix;
        hint.focused = record.Length == 0 ? prefix : prefix.Length == 0 ? record : prefix + "   ·   " + record;
    }

    public void OnSelect(BaseEventData eventData) => label.text = focused;

    public void OnDeselect(BaseEventData eventData) => label.text = idle;
}
