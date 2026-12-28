using System;
using System.Collections.Generic;
using CP_SDK.UI.Components;
using GuildSaber.Mod.Helpers;
using GuildSaber.Mod.Resources;
using HMUI;
using TMPro;
using UnityEngine;
using Zenject;
using SdkDropdown = CP_SDK.XUI.XUIDropdown;

namespace GuildSaber.Mod.Features.Common.UI.Components;

/// <summary>
/// Applies GuildSaber styling and keeps dropdown callers compatible across ChatPlex SDK versions.
/// In 6.4.0, <c>SetOptions</c> took only the options list. By 6.4.4 it also took a notification flag,
/// so the wrapper binds to the signature provided by the installed SDK.
/// </summary>
public class GSDropdown : SdkDropdown
{
    private static readonly Func<SdkDropdown, List<string>, bool, SdkDropdown> _setOptions = BindSetOptions();
    private readonly TMP_FontAsset _font;

    public GSDropdown(string name, List<string>? options, TMP_FontAsset font) : base(name, options)
        => (_font, _) = (font, OnReady(ApplyStyle));

    public GSDropdown(List<string>? options, TMP_FontAsset font) : base("GuildSaberDropdown", options)
        => (_font, _) = (font, OnReady(ApplyStyle));

    private static TMP_FontAsset Font => StaticContext.Container
        .ResolveId<TMP_FontAsset>(ResourceMap.TekoMedium);

    private static Func<SdkDropdown, List<string>, bool, SdkDropdown> BindSetOptions()
    {
        if (typeof(SdkDropdown).GetMethod(nameof(SetOptions), [typeof(List<string>), typeof(bool)]) is { } method)
            return method.ToDelegate<Func<SdkDropdown, List<string>, bool, SdkDropdown>>();

        var legacy = typeof(SdkDropdown).GetMethod(nameof(SetOptions), [typeof(List<string>)])!
            .ToDelegate<Func<SdkDropdown, List<string>, SdkDropdown>>();
        return (dropdown, options, _) => legacy(dropdown, options);
    }

    public new static XUIDropdown Make(List<string>? options = null) => new(options, Font);
    public new static XUIDropdown Make(string name, List<string>? options = null) => new(options, Font);

    private void ApplyStyle(CDropdown element)
    {
        element.transform.Find("BG")
            .GetComponent<ImageView>()
            .color = new Color(0.0f, 0.0f, 0.0f, 0.9f);

        foreach (var text in element.GetComponentsInChildren<TextMeshProUGUI>()) text.font = _font;
    }

    public new XUIDropdown OnValueChanged(Action<int, string> functor, bool add = true)
        => (XUIDropdown)OnReady(x => x.OnValueChanged(functor, add));

    public new XUIDropdown SetActive(bool active) => (XUIDropdown)OnReady(x => x.gameObject.SetActive(active));

    public new XUIDropdown SetInteractable(bool interactable)
        => (XUIDropdown)OnReady(x => x.SetInteractable(interactable));

    public new XUIDropdown SetValue(string value, bool notify = true)
        => (XUIDropdown)OnReady(x => x.SetValue(value, notify));

    public XUIDropdown Bind(ref XUIDropdown target) => target = this;

#pragma warning disable CS0109 // Only one overload hides a base method in each SDK version.
    public new XUIDropdown SetOptions(List<string> options) => SetOptions(options, true);

    public new XUIDropdown SetOptions(List<string> options, bool notifyOnValueChanged)
        => (XUIDropdown)_setOptions(this, options, notifyOnValueChanged);
#pragma warning restore CS0109
}