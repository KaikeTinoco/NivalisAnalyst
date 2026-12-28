# NivalisAnalyst

An in-game venue diagnostics and AI advisor mod for **Nivalis Nights** (**BepInEx 6 IL2CPP / .NET 6**).

NivalisAnalyst combines an **instant, offline deterministic engine** with an **optional, on-demand AI advisor** (local Ollama or any OpenAI-compatible cloud/local API) to help you improve venue ratings, balance capacity, protect outdoor seating from rain/snow, align pricing with **Nivalis Price Advisor**, manage greenhouses, and plan decorations, menu additions, and upgrades.

---

## Screenshots

### Venue Overview
![Venue Overview](docs/screenshots/venue-overview.jpg)

### Venue Reviews
![Venue Reviews](docs/screenshots/venue-reviews.jpg)

### Greenhouse Overview
![Greenhouse Overview](docs/screenshots/greenhouse-overview.jpg)

### Greenhouse Crop Demand & Modules
![Greenhouse Crop Demand & Modules](docs/screenshots/greenhouse-crops-modules.jpg)

### Greenhouse Modules & Upgrades
![Greenhouse Modules & Upgrades](docs/screenshots/greenhouse-modules-upgrades.jpg)

---

## Features

- **Hybrid Architecture (Works 100% Offline):**
  - The **deterministic C# engine** instantly evaluates **7 venue pillars** with zero LLM latency or GPU usage:
    1. **Reviews:** Aggregates structured root-cause flags directly from game reviews (`WasOrderTaken`, `AllFoodDelivered`, `RestaurantCleanliness`, `RainDiscomfort`, `SnowDiscomfort`, `FurnitureComfort`, `ServiceQuality`).
    2. **Pricing & Menu:** Compares active menu prices against suggestions and highlights open menu slots with recommended recipes.
    3. **Demographics Fit:** Matches district customer shares against menu satisfaction and preferred/disliked furniture styles.
    4. **Capacity & Demand:** Detects **Overbooking**, **Underutilized** seating, and **Safe Expansion (`X -> Y` seats/tables)** without hurting ratings.
    5. **Cleanliness:** Combines current cleanliness score, review complaints, and cleaner coverage.
    6. **Comfort, Weather & Decorations:** Flags uncovered seats when rain/snow hurts reviews (recommends umbrellas/covers), worn/decayed furniture, stolen pieces, free decoration spots, and missing **next-level upgrade** requirements.
    7. **Operations & Stock:** Monitors low-stock recipes, crafting errors, normal/fridge storage capacity, and staff happiness / quit risk.
  - The **optional AI Advisor** consumes a compact pre-computed JSON snapshot (never asking the LLM to guess math) and returns a prioritized action plan tailored to the selected report language (`pt-BR`, `en-US`, etc.).

- **Read-Only Synergy with `Nivalis Price Advisor`:**
  - Automatically detects `nivalis.priceadvisor` as a soft dependency via reflection.
  - Reuses `NivalisPriceAdvisor`'s `TargetSatisfaction` and price/recipe calculations so recommendations stay aligned.
  - If `Nivalis Price Advisor` is not installed (or updates change an internal signature), falls back gracefully to native game formulas.

- **Greenhouse Helper Mode (`[ Venues ]` / `[ Greenhouse ]` Toggle + `GH Helper` Button):**
  - Cross-references every active venue menu to show **what to plant next** (prioritizing low-stock ingredients and crops used across multiple dishes/venues) and alerts when a venue has `Use Greenhouse Stock` disabled.
  - Inspects installed **modules**, empty/ready slots, `Auto-Harvest`/`Auto-Plant`, seed counts, compatible unlocked modules, and Farming-level gated upgrades.
  - Calculates **target environment sliders** (temperature, humidity, brightness normalized to `0-100%`) weighted for active/recommended crops, checks composting bonuses, and ranks unlocked upgrades by ROI.
  - Tells you **how and when to expand**: `Optimize Active First`, `Expand Storage`, `Add Modules (X -> Y)`, or `New Greenhouse Ready`.
  - Injects a **GH Helper** button into `GreenhouseConsoleUI` and supports both offline diagnostics and on-demand AI advice.

- **Nivalis Dark Window Dashboard (`F7` / `VenueWindow` & `GreenhouseConsoleUI` Buttons):**
  - Native **dark translucent rounded window** with subtle `1.5px` hairline frame, flat interior surfaces separated by `1px` dividers (no cluttered nested boxes or neon borders), and native game fonts (`TitleFont` + `BodyFont`).
  - **Asymmetric Verdict Banner:** Large health score + human-readable operational verdict paired with 3 inline metrics (`Rating` / `Modules`, `Price Advisor` / `Expansion`, `Capacity` / `Venue Crops`).
  - **2-Column Overview (63% Main / 37% Telemetry):** Prioritized Action Queue and aligned **Menu & Pricing** / **What to Plant Now** tables on the left; **Pillar Scores** and normalized **Operations & Comfort** / **Environment Targets** (`0-100%`) meters on the right.
  - **Secondary Views:** Structured **Reviews** view (with root-cause summary) and **Modules & Crops** view (Venue Crop Demand table, Installed Modules with growth progress bars and automation flags, and Upgrades table).
  - **7 WCAG-AA Verified Dark Themes:** `Obsidian` (default), `Amber`, `Cyan`, `Emerald`, `Crimson`, `Violet`, and `Mono` (all verified above `5.88:1` minimum contrast).
  - **Direct Mouse-Wheel Scroll & Visible Draggable Scrollbars:** Mouse-wheel scrolling works reliably under Unity's `InputSystem` even while the game is paused, with draggable scrollbar handles and a **draggable window header**.
  - **Persistent UI State (`com.kaikdev.nivalis.analyst.ui-state.json`):** Remembers your last **mode**, **tab**, **venue/greenhouse**, **scroll positions**, **theme**, and **window offset** across closes and game restarts.
  - **Live AI Streaming Progress:** Supports Ollama NDJSON and OpenAI-compatible SSE streaming with elapsed timer, chunk/char counters, cancel support, and an idle timeout that resets on every streamed chunk.
  - **Optional `PauseWhileOpen`:** Freeze in-game time while inspecting diagnostics.

- **VRAM-Friendly & Secret-Safe AI Client:**
  - Local **Ollama** preset uses `/api/chat` with `keep_alive: 0` by default so models unload from VRAM right after replying.
  - Cloud/local OpenAI-compatible presets: **Gemini**, **OpenRouter** (e.g., `nousresearch/hermes-3-llama-3.1-8b`), **OpenAI**, and **Custom** (LM Studio, `llama.cpp`, local Hermes servers).
  - API keys are never written to `BepInEx/LogOutput.log`, and error messages are sanitized (`[REDACTED]`).

---

## Keyboard Shortcuts (While Panel Is Open)

| Key | Action |
|---|---|
| `F7` *(configurable)* | Toggle panel open / close |
| `Esc` | Close panel |
| `1` / `2` / `3` | Switch tabs (`Overview`, `Reviews` or `Modules & Crops`, `AI Advisor`) |
| `[` / `]` | Previous / next venue or greenhouse |
| `Up` / `Down` | Scroll active view (`70px`) |
| `PgUp` / `PgDn` | Page scroll active view (`280px`) |
| Mouse wheel | Scroll whichever column/pane is under the cursor |

---

## Requirements

- **Nivalis Nights** (Steam)
- **BepInEx 6 (Unity IL2CPP x64)**, tested against `6.0.0-be.788` (Unity `2020.3.49f1`, `.NET 6.0.7`)
- *(Optional)* **Nivalis Price Advisor** (`nivalis.priceadvisor`) for aligned pricing/recipe recommendations
- *(Optional)* **Ollama** or an API key for cloud AI analysis

---

## Installation

### Windows
1. Install **BepInEx 6 IL2CPP** into your `Nivalis Nights` folder.
2. Copy `NivalisAnalyst.Plugin.dll` and `NivalisAnalyst.Core.dll` into:
   ```text
   Nivalis Nights\BepInEx\plugins\NivalisAnalyst\
   ```
3. Launch the game once to generate `BepInEx\config\com.kaikdev.nivalis.analyst.cfg`.

### Linux / Steam Deck (Proton)
1. Ensure Steam launch options include:
   ```text
   WINEDLLOVERRIDES="winhttp=n,b" %command%
   ```
2. Copy both DLLs into:
   ```text
   ~/.local/share/Steam/steamapps/common/Nivalis Nights/BepInEx/plugins/NivalisAnalyst/
   ```

---

## Configuration (`BepInEx/config/com.kaikdev.nivalis.analyst.cfg`)

Also editable in-game via **NivalisModDeck**.

| Section | Key | Default | Description |
|---|---|---|---|
| `General` | `ToggleKey` | `F7` | Hotkey to open/close the panel |
| `General` | `InjectVenueButton` | `true` | Adds an `AI Analyst` button to `VenueWindow` and `GH Helper` to `GreenhouseConsoleUI` |
| `General` | `PauseWhileOpen` | `false` | Pause in-game time while the dashboard is open |
| `General` | `ReportLanguage` | `pt-BR` | Output language for AI reports (`pt-BR`, `en-US`, etc.) |
| `General` | `MaxReviewsInPrompt` | `25` | Max reviews sent to AI (prioritizes negative/neutral) |
| `AI` | `ProviderPreset` | `Ollama` | `Ollama`, `Gemini`, `OpenRouter`, `OpenAI`, or `Custom` |
| `AI` | `Model` | `qwen2.5:7b` | Model identifier for the chosen preset |
| `AI` | `OllamaBaseUrl` | `http://127.0.0.1:11434` | Local Ollama base URL |
| `AI` | `OllamaKeepAlive` | `0` | `0` unloads the model from VRAM after each call |
| `AI` | `CustomEndpointUrl` | `""` | Full `/v1/chat/completions` URL for `Custom` preset |
| `AI` | `ApiKey` | `""` | Secret key (cloud / authenticated Custom only; never logged) |
| `AI` | `TimeoutSeconds` | `180` | Idle HTTP timeout in seconds (resets on each streamed chunk) |
| `Integration` | `UsePriceAdvisorIfPresent` | `true` | Enable read-only `NivalisPriceAdvisor` integration |
| `Integration` | `FallbackTargetSatisfaction` | `80` | Target satisfaction % when Price Advisor is absent |

### Provider Examples

- **Local Ollama (default):**
  - `ProviderPreset = Ollama`
  - `Model = qwen2.5:7b` (or lighter 3B-4B quantized models if VRAM is tight)
  - `OllamaKeepAlive = 0`
- **Google Gemini:**
  - `ProviderPreset = Gemini`
  - `Model = gemini-2.5-flash`
  - `ApiKey = <your Gemini API key>`
- **OpenRouter (Hermes & others):**
  - `ProviderPreset = OpenRouter`
  - `Model = nousresearch/hermes-3-llama-3.1-8b`
  - `ApiKey = <your OpenRouter API key>`
- **Custom OpenAI-Compatible (LM Studio / llama.cpp / local Hermes):**
  - `ProviderPreset = Custom`
  - `CustomEndpointUrl = http://127.0.0.1:8080/v1/chat/completions`
  - `Model = hermes-3`

---

## Building from Source

Requires the **.NET 8 SDK** (targets `net6.0` for the mod/core and `net8.0` for xUnit tests).

```bash
# Run unit tests (no game required)
dotnet test NivalisAnalyst.sln

# Build and deploy plugin directly into your Nivalis Nights folder
dotnet build src/NivalisAnalyst.Plugin/NivalisAnalyst.Plugin.csproj -c Release -p:DeployToGame=true

# Override game directory if installed elsewhere
NIVALIS_GAME_DIR="/path/to/Nivalis Nights" dotnet build src/NivalisAnalyst.Plugin/NivalisAnalyst.Plugin.csproj -c Release -p:DeployToGame=true
```

---

## License

This project is licensed under the **Apache License 2.0**. See the [LICENSE](LICENSE) file for the full text.
