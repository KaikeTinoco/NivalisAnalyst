using System.Text.Json;
using NivalisAnalyst.Core.Models;

namespace NivalisAnalyst.Core.AI;

public static class GreenhousePromptBuilder
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public static BuiltPrompt Build(
        GreenhouseSnapshot snapshot,
        GreenhouseDiagnosticsReport report,
        string reportLanguage = "pt-BR")
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(report);

        string lang = string.IsNullOrWhiteSpace(reportLanguage) ? "pt-BR" : reportLanguage.Trim();

        string systemPrompt = $"""
            You are NivalisAnalyst (Greenhouse Helper mode), a practical greenhouse & supply-chain advisor for Nivalis Nights.
            Write your entire response in language: {lang}.
            Rules:
            - Ground every claim STRICTLY in the provided JSON data. Never invent crop names, prices, or module stats.
            - Explicitly connect planting choices to the player's active venues and dishes.
            - Clearly explain what to do next for progression (Farming level, compost, best ROI upgrades, better unlocked modules).
            - Clearly state HOW and WHEN to expand: optimize existing modules first, expand storage, add X -> Y modules (and which types), or acquire a new greenhouse.
            - Format cleanly for a compact in-game panel using plain headings and short bullets (no wide markdown tables).
            Sections required:
            1. Executive Summary (2-3 sentences)
            2. What to Plant Now (tied to venues & dishes)
            3. Modules, Automation & Environment Tuning (Temp / Humidity / Brightness + compost)
            4. Progression & Upgrades (Farming level, upgrades, better modules)
            5. How & When to Expand (exact next expansion step)
            """;

        var payload = new
        {
            greenhouse = new
            {
                name = snapshot.GreenhouseName,
                day = snapshot.CurrentDay,
                health = report.OverallHealthScore,
                farmingLevel = snapshot.FarmingLevel,
                conditionsUnlocked = snapshot.ConditionsSetupUnlocked,
                upgradesUnlocked = snapshot.UpgradesUnlocked,
                hasConsole = snapshot.HasConsole,
                ownedGreenhouses = snapshot.OwnedGreenhousesCount,
                totalGreenhouses = snapshot.TotalGreenhousesInGame,
                nextGreenhousePrice = snapshot.NextAvailableGreenhousePrice,
                dailyCost = Math.Round(snapshot.DailyCost, 1)
            },
            environment = report.EnvironmentTarget,
            bonuses = new
            {
                compostingMachines = snapshot.CompostingMachinesCount,
                hasCompost = snapshot.HasCompost,
                compostSpeedBonusPct = Math.Round(snapshot.CompostSpeedBonus * 100, 0),
                upgradeYieldBonusPct = Math.Round(snapshot.UpgradeYieldBonus * 100, 0),
                upgradeSpeedBonusPct = Math.Round(snapshot.UpgradeSpeedBonus * 100, 0),
                xpYieldBonusPct = Math.Round(snapshot.ExperienceYieldBonus * 100, 0),
                xpSpeedBonusPct = Math.Round(snapshot.ExperienceSpeedBonus * 100, 0)
            },
            storage = new
            {
                normal = $"{snapshot.StorageNormalUsed}/{snapshot.StorageNormalCapacity}",
                fridge = $"{snapshot.StorageFridgeUsed}/{snapshot.StorageFridgeCapacity}"
            },
            expansion = new
            {
                status = report.Expansion.Status.ToString(),
                report.Expansion.CurrentModules,
                report.Expansion.RecommendedTargetModules,
                report.Expansion.RecommendedModulesToBuy,
                report.Expansion.Rationale
            },
            venuesNotUsingGreenhouseStock = snapshot.VenuesNotUsingGreenhouseStock,
            venueCropDemands = snapshot.VenueCropDemands.Take(15),
            plantingRecommendations = report.PlantingRecommendations,
            modules = snapshot.Modules.Take(20).Select(m => new
            {
                m.ModuleName,
                m.IsPlanted,
                crop = m.PlantedCropName,
                m.ReadyForHarvest,
                growthPct = Math.Round(m.GrowthProgress * 100, 0),
                speedPct = m.GrowthSpeedPercent,
                condPct = Math.Round(m.ConditionFactor * 100, 0),
                m.AutoHarvest,
                m.AutoPlant,
                m.AvailableSeeds
            }),
            availableModules = snapshot.AvailableModuleTypes.Take(12).Select(m => new
            {
                m.Name,
                m.BasePrice,
                m.RequiredFarmingLevel,
                m.IsLocked,
                yieldPct = Math.Round(m.YieldBonus * 100, 0),
                speedPct = Math.Round(m.GrowthSpeedBonus * 100, 0)
            }),
            pendingUpgrades = snapshot.Upgrades.Where(u => !u.IsOwned).Take(10).Select(u => new
            {
                u.Name,
                u.BuyPrice,
                u.RequiredFarmingLevel,
                u.IsUnlocked,
                yieldPct = Math.Round(u.YieldBonus * 100, 0),
                speedPct = Math.Round(u.GrowthSpeedBonus * 100, 0)
            }),
            pillars = report.Pillars,
            findings = report.Findings.Take(12).Select(f => new
            {
                severity = f.Severity.ToString(),
                pillar = f.Pillar.ToString(),
                f.Title,
                f.Evidence,
                f.Recommendation
            })
        };

        return new BuiltPrompt(systemPrompt, JsonSerializer.Serialize(payload, JsonOptions));
    }
}
