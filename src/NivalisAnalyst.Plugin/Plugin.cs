using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using NivalisAnalyst.Plugin.Collectors;
using NivalisAnalyst.Plugin.Config;
using NivalisAnalyst.Plugin.Integrations;
using NivalisAnalyst.Plugin.Patches;
using NivalisAnalyst.Plugin.UI;

namespace NivalisAnalyst.Plugin;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
[BepInDependency(PriceAdvisorBridge.PriceAdvisorGuid, BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BasePlugin
{
    public const string PluginGuid = "com.kaikdev.nivalis.analyst";
    public const string PluginName = "Nivalis Analyst";
    public const string PluginVersion = "1.0.0";

    private Harmony? _harmony;

    public override void Load()
    {
        ManualLogSource log = Log;
        var config = new AnalystConfig(base.Config);
        var priceAdvisor = new PriceAdvisorBridge(log);
        priceAdvisor.Initialize(config.UsePriceAdvisorIfPresent.Value);

        var collector = new GameDataCollector(log, config, priceAdvisor);
        var ghCollector = new GreenhouseDataCollector(log, collector);

        var driver = AddComponent<AnalystDriver>();
        string uiStatePath = Path.Combine(Paths.ConfigPath, $"{PluginGuid}.ui-state.json");
        _ = new AnalystPanelController(log, config, collector, ghCollector, driver.transform, uiStatePath);

        VenueWindowPatch.Initialize(log, config);
        GreenhouseConsolePatch.Initialize(log, config);
        try
        {
            _harmony = new Harmony(PluginGuid);
            _harmony.PatchAll(typeof(VenueWindowPatch));
            _harmony.PatchAll(typeof(GreenhouseConsolePatch));
        }
        catch (Exception ex)
        {
            log.LogWarning($"Harmony patch failed (hotkey remains active): {ex.Message}");
        }

        log.LogInfo($"{PluginName} {PluginVersion} loaded. Press {config.ToggleKey.Value} in-game to open. " +
                    $"PriceAdvisor={(priceAdvisor.IsActive ? "integrated" : priceAdvisor.IsInstalled ? "detected/fallback" : "not installed")}.");
    }

    public override bool Unload()
    {
        _harmony?.UnpatchSelf();
        return base.Unload();
    }
}
