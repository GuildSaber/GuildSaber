using System;
using UnityEngine;

namespace GuildSaber.Mod.Features.MenuTweaks.RankedMapStats;

/// <summary>
/// Destroys stale copies of the ranked stats UI made when another mod clones the levelParamsPanel
/// (e.g. NalulunaLevelDetail, BetterSongList).
/// </summary>
internal sealed class RankedMapStatsCloneGuard : MonoBehaviour
{
    // Not serialized, so clones made by Instantiate start as false.
    [NonSerialized]
    private bool _isOriginal;

    private void Start()
    {
        if (!_isOriginal)
            Destroy(gameObject);
    }

    public void MarkAsOriginal() => _isOriginal = true;
}