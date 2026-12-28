using BepInEx.Logging;
using HarmonyLib;
using Nivalis;
using Nivalis.UI.Greenhouse;
using NivalisAnalyst.Plugin.Config;
using NivalisAnalyst.Plugin.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace NivalisAnalyst.Plugin.Patches;

[HarmonyPatch(typeof(GreenhouseConsoleUI))]
public static class GreenhouseConsolePatch
{
    private const string ButtonObjectName = "NivalisAnalyst_GreenhouseButton";

    private static ManualLogSource? _log;
    private static AnalystConfig? _config;
    private static Greenhouse? _lastGreenhouse;

    public static Greenhouse? LastSelectedGreenhouse => _lastGreenhouse;

    public static void Initialize(ManualLogSource log, AnalystConfig config)
    {
        _log = log;
        _config = config;
    }

    [HarmonyPatch(nameof(GreenhouseConsoleUI.LoadGreenhouse))]
    [HarmonyPostfix]
    public static void LoadGreenhousePostfix(GreenhouseConsoleUI __instance, Greenhouse greenhouse)
    {
        if (greenhouse != null) _lastGreenhouse = greenhouse;
        TryInjectButton(__instance);
    }

    [HarmonyPatch(nameof(GreenhouseConsoleUI.Show))]
    [HarmonyPostfix]
    public static void ShowPostfix(GreenhouseConsoleUI __instance)
    {
        TryInjectButton(__instance);
    }

    private static void TryInjectButton(GreenhouseConsoleUI? ui)
    {
        if (ui == null || _config == null || !_config.InjectVenueButton.Value)
            return;

        try
        {
            _lastGreenhouse = ui._greenhouse?.Greenhouse ?? _lastGreenhouse;

            Transform headerParent = ui.greenhouseHeader != null ? ui.greenhouseHeader.transform : ui.transform;
            if (headerParent.Find(ButtonObjectName) != null)
                return;

            var go = new GameObject(ButtonObjectName);
            go.transform.SetParent(headerParent, false);

            var img = go.AddComponent<Image>();
            img.color = new Color(0.10f, 0.48f, 0.34f, 0.96f);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-18f, 0f);
            rt.sizeDelta = new Vector2(126f, 34f);

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener((UnityAction)(() =>
            {
                AnalystPanelController.Instance?.OpenForGreenhouse(_lastGreenhouse);
            }));

            var textGo = new GameObject("Label");
            textGo.transform.SetParent(go.transform, false);
            var tmp = textGo.AddComponent<TextMeshProUGUI>();
            var font = AnalystPanelBuilder.FindFont();
            if (font != null) tmp.font = font;
            tmp.text = "GH Helper";
            tmp.fontSize = 15f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            AnalystPanelBuilder.Stretch(tmp.rectTransform, 4f, 4f, 2f, 2f);

            _log?.LogInfo("Injected 'GH Helper' button into GreenhouseConsoleUI.");
        }
        catch (Exception ex)
        {
            _log?.LogWarning($"Could not inject 'GH Helper' button into GreenhouseConsoleUI: {ex.Message}");
        }
    }
}
