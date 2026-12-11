# Contribution evidence

How the files in `src/` were chosen, so a reviewer can check the claim that they are my work.

- **Source of truth:** the team's private Git repository (Sept 2025 – May 2026; 6 authors; final branch `Trial_Fix`, last commit 17 May 2026).
- **Method:** `git blame -w` on every C# file the team wrote (third-party packages excluded), counting the lines whose last author is me. This measures who wrote the code that shipped, not who designed or tested it, so it is evidence, not a full account.
- **Rule for inclusion:** a file is published here only if I wrote at least 90% of its final lines (files under 30 lines skipped). Code I co-wrote with teammates (for example parts of the pickpocketing UI, the delivery UI, the tutorial NPC and the player inventory) stays in the private team repository.

| Measure | Value |
|---|---|
| Team-written C# in the final version | 45,894 lines in 233 files |
| Of which last written by me | 20,531 lines (about 45%) |
| My non-merge commits | 114 of 476 (the most of the six authors) |
| Files published here | 47 C# files (16,186 lines) and 10 UI Toolkit layouts/styles (UXML/USS) |

## Published files

| File | My lines / total |
|---|---|
| `BoatController.cs` | 474 / 499 |
| `Code/Activites/CartActivity/CartActivityAction.cs` | 205 / 205 |
| `Code/Activites/ChestActivity/ChestStealAction.cs` | 344 / 344 |
| `Code/Activites/ChestActivity/ChestStealInventory.cs` | 344 / 344 |
| `Code/Activites/ChestActivity/TreasureChestLidAnimator.cs` | 180 / 180 |
| `Code/Activites/Core/HireWorkerAction.cs` | 508 / 545 |
| `Code/Activites/Core/HouseMarketAction.cs` | 478 / 478 |
| `Code/Activites/Core/OwnedWorkerEntry.cs` | 56 / 56 |
| `Code/Activites/Core/WorkerWateringVisuals.cs` | 458 / 458 |
| `Code/Activites/FarmingActivity/FarmStealAction.cs` | 331 / 331 |
| `Code/Activites/FishingActivity/FisherSlaveAI.cs` | 608 / 608 |
| `Code/Activites/FishingActivity/FishingSpotAction.cs` | 76 / 76 |
| `Code/Activites/MarketActivity/MarketStealAction.cs` | 228 / 228 |
| `Code/Activites/MarketActivity/MarketStealInventory.cs` | 135 / 135 |
| `Code/Activites/ThiefActivity/BaseStealAction.cs` | 324 / 333 |
| `Code/Activites/ThiefActivity/ItemDatabaseAutoFillEditor.cs` | 35 / 35 |
| `Code/Activites/ThiefActivity/NPCVisionDetection.cs` | 148 / 148 |
| `Code/Activites/ThiefActivity/NpcPickpocketInventory.cs` | 514 / 516 |
| `Code/Activites/ThiefActivity/PlayerStealth.cs` | 241 / 244 |
| `Code/Activites/ThiefActivity/PoliceAI.cs` | 1545 / 1545 |
| `Code/Activites/ThiefActivity/PoliceSpawnManager.cs` | 1010 / 1019 |
| `Code/Activites/ThiefActivity/StealingProgression.cs` | 258 / 258 |
| `Code/Activites/ThiefActivity/ThiefActivityAction.cs` | 471 / 522 |
| `Code/Activites/ThiefActivity/ThiefSlaveAI.cs` | 1698 / 1698 |
| `Code/Activites/ThiefActivity/ThiefSlaveInteractionAction.cs` | 113 / 113 |
| `Code/Activites/ThiefActivity/WitnessNPCVoice.cs` | 339 / 339 |
| `Code/Game&Env/Player/GameInput.cs` | 191 / 193 |
| `Code/Game&Env/Player/PlayerAttributes/MeritService.cs` | 140 / 140 |
| `Code/Inventory/Sctipts/Market/MarketUI.cs` | 543 / 547 |
| `Code/InventoryDock.cs` | 44 / 44 |
| `Code/Items/CartController.cs` | 188 / 190 |
| `Code/MarketItemUI.cs` | 34 / 34 |
| `Code/MarketSlot.cs` | 35 / 35 |
| `Code/SellItemUI.cs` | 65 / 65 |
| `Code/SellSlot.cs` | 43 / 43 |
| `Editor/CartPrefabSetup.cs` | 239 / 239 |
| `Editor/HouseInteriorSetup.cs` | 227 / 227 |
| `Editor/MarketCatalogSync.cs` | 290 / 290 |
| `GameUI/CartInventory/CartInventoryUIController.cs` | 348 / 348 |
| `GameUI/Chest/ChestLockpickUIController.cs` | 1020 / 1020 |
| `GameUI/Core/InventoryTooltip.cs` | 81 / 81 |
| `GameUI/Core/UIControllerBase.cs` | 71 / 71 |
| `GameUI/Core/UIPopupController.cs` | 86 / 86 |
| `GameUI/HorseInventory/HorseInventoryUIController.cs` | 360 / 360 |
| `GameUI/HouseMarket/HouseMarketUIController.cs` | 546 / 546 |
| `GameUI/Thief/CaughtRespawnUIController.cs` | 275 / 275 |
| `GameUI/WorkerPurchase/WorkerPurchaseUIController.cs` | 239 / 239 |
