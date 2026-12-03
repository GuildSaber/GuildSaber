using System.Collections.Generic;
using CP_SDK.XUI;
using CP_SDK_BS.UI;
using GuildSaber.Mod.Features.GuildSaber.Runtime;
using GuildSaber.Mod.Features.MenuTweaks.RankedMapStats;
using GuildSaber.Mod.Features.PlayerCard.UI;
using Zenject;

namespace GuildSaber.Mod.Features.GuildSaber.Settings;

public class GuildSaberSettingsView : ViewController<GuildSaberSettingsView>
{
    /// <remarks>
    /// Order must be retained as it is used to set the dropdown value based on the enum index.
    /// </remarks>
    private readonly List<string> _apiEnvironments =
        [nameof(ApiEnv.Prod), nameof(ApiEnv.Dev) + " (Default)", nameof(ApiEnv.Local), nameof(ApiEnv.Custom)];

    [Inject] private readonly GuildSaberConfig _config = null!;
    [Inject] private readonly GuildSaberManager _guildSaberManager = null!;
    [Inject] private readonly PlayerCardSettings _playerCardSettings = null!;
    [Inject] private readonly RankedMapStats _rankedMapStats = null!;

    private XUIDropdown _apiDropdown = null!;
    private XUITextInput _customApiUrl = null!;
    private XUIToggle _displayMapRankedStatsToggle = null!;

    protected override void OnViewCreation() => Templates.FullRectLayoutMainView(
            XUIText.Make("API environment:"),
            XUIDropdown.Make()
                .Bind(ref _apiDropdown)
                .SetOptions(_apiEnvironments)
                .OnValueChanged(OnApiEnvChanged),
            XUITextInput.Make("Custom API URL")
                .Bind(ref _customApiUrl)
                .OnValueChanged(SetCustomApiUrl),
            XUIText.Make("Display RankedMap Stats:"),
            XUIToggle.Make()
                .OnValueChanged(OnDisplayMapRankedStatsChanged)
                .Bind(ref _displayMapRankedStatsToggle),
            XUISecondaryButton.Make("Player card settings")
                .SetWidth(40)
                .SetHeight(5)
                .OnClick(_playerCardSettings.Present))
        .OnReady(_ => UpdateValues())
        .BuildUI(transform);

    public void UpdateValues()
    {
        _displayMapRankedStatsToggle.SetValue(_config.RankedMapStats.Enabled, false);
        _apiDropdown.SetValue((int)_config.ApiEnv >= 0 && (int)_config.ApiEnv < _apiEnvironments.Count
            ? _apiEnvironments[(int)_config.ApiEnv]
            : "", false);
        _customApiUrl.SetValue(_config.CustomApiUrl ?? "", false).SetActive(_config.ApiEnv == ApiEnv.Custom);
    }

    private void OnApiEnvChanged(int index, string value)
    {
        var server = (ApiEnv)index == ApiEnv.Custom ? _config.CustomServer : GuildSaberServer.Preset((ApiEnv)index);
        if (server is null)
        {
            UpdateValues();
            ShowKeyboardModal(_config.CustomApiUrl ?? "http://", SetCustomApiUrl);
            return;
        }

        _ = _guildSaberManager.SelectServerAsync(server);
        UpdateValues();
    }

    private void SetCustomApiUrl(string value)
    {
        if (GuildSaberServer.ParseCustom(value) is not { } server)
        {
            UpdateValues();
            ShowMessageModal("Enter an HTTP or HTTPS API address, such as http://192.168.1.10:5042.",
                () => ShowKeyboardModal(value, SetCustomApiUrl));
            return;
        }

        _ = _guildSaberManager.SelectServerAsync(server);
        UpdateValues();
    }

    private void OnDisplayMapRankedStatsChanged(bool value)
    {
        _config.RankedMapStats.Enabled = value;
        _rankedMapStats.Refresh();
    }
}