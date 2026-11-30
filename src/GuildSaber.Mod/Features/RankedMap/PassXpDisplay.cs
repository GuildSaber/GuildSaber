using System.Globalization;
using UnityEngine;

namespace GuildSaber.Mod.Features.RankedMap;

internal static class PassXpDisplay
{
    public static readonly Color32 Color = new(0x8C, 0xE8, 0xC8, 0xFF);

    public static string FormatGain(Xp xp)
    {
        var amount = (float)xp;
        var value = amount.ToString(
            amount is < 0.01f or >= 1_000_000_000f ? "0.##E+0" : "#,0.##",
            CultureInfo.CurrentCulture
        );

        return $"+{value} XP";
    }
}