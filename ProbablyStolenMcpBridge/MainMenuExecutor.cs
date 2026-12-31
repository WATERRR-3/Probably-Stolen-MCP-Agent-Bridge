using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace ProbablyStolenMcpBridge
{
    public static class MainMenuExecutor
    {
        public static JObject TryExecute(string key, JObject p)
        {
            switch (key)
            {
                case "new_game":
                case "start_new_game":
                    return DoStartNewGame(key, p);
                case "load_game":
                    return DoLoadGame(key);
                case "autosave_now":
                    return DoAutosaveNow(key);
                case "quit_to_menu":
                    return DoQuitToMenu(key);
                default:
                    return null;
            }
        }

        private static JObject DoStartNewGame(string action, JObject p)
        {
            if (MainMenuUIController.Instance == null)
            {
                return Fail(action, "MainMenuUIController not available (must be on main_menu scene)");
            }
            if (NewGameData.Instance == null)
            {
                return Fail(action, "NewGameData.Instance not available");
            }

            string scenarioId = ExtendedActionExecutor.GetStringParam(p, "scenarioId", "apprentice");
            string difficultyId = ExtendedActionExecutor.GetStringParam(p, "difficultyId", Difficulty.NORMAL);
            bool skipIntro = ExtendedActionExecutor.GetBoolParam(p, "skipIntro", false);
            bool endlessMode = ExtendedActionExecutor.GetBoolParam(p, "endlessMode", false);
            bool disableTutorialHint = ExtendedActionExecutor.GetBoolParam(p, "disableTutorialHint", true);

            StartingScenario scenario = StartingScenario.Get(scenarioId);
            if (scenario == null)
            {
                return Fail(action, "Unknown scenarioId: " + scenarioId);
            }
            if (!scenario.CanStart())
            {
                return Fail(action, "Scenario cannot be started in this build: " + scenarioId);
            }

            Difficulty diff = Difficulty.Get(difficultyId);
            if (diff == null)
            {
                return Fail(action, "Unknown difficultyId: " + difficultyId);
            }

            var selectedPerks = new List<StartingPerk>();
            JArray perkIds = p["perks"] as JArray;
            if (perkIds != null)
            {
                for (int i = 0; i < perkIds.Count; i++)
                {
                    if (perkIds[i] == null || perkIds[i].Type == JTokenType.Null) continue;
                    string pid = perkIds[i].Value<string>();
                    if (string.IsNullOrWhiteSpace(pid)) continue;
                    StartingPerk perk = StartingPerk.GetPerkById(pid);
                    if (perk == null)
                    {
                        return Fail(action, "Unknown perk id: " + pid);
                    }
                    selectedPerks.Add(perk);
                }
            }

            NewGameData ng = NewGameData.Instance;
            ng.startType = scenario.startType;
            ng.startScenarioId = scenario.id;
            ng.difficultyId = diff.id;
            ng.hardMode = diff.id == Difficulty.HARD || diff.id == Difficulty.CHALLENGE;
            ng.skipIntro = skipIntro || scenario.skipIntro;
            ng.endlessMode = endlessMode;
            ng.disableTutorialHint = disableTutorialHint;
            ng.startingPerks = selectedPerks;

            MainMenuUIController.Instance.StartNewGameClick();
            return Ok(action, "Started new game", new JObject
            {
                ["scenarioId"] = scenario.id,
                ["difficultyId"] = diff.id,
                ["skipIntro"] = ng.skipIntro,
                ["endlessMode"] = ng.endlessMode,
                ["perkCount"] = selectedPerks.Count
            });
        }

        private static JObject DoLoadGame(string action)
        {
            if (MainMenuUIController.Instance != null)
            {
                if (!MainMenuUIController.Instance.IsPreviousSaveExist())
                {
                    return Fail(action, "No previous save exists");
                }
                MainMenuUIController.Instance.OnContinueClick();
                return Ok(action, "Loaded previous save from main menu");
            }
            if (!SaveManager.HasSave())
            {
                return Fail(action, "No save file exists");
            }
            SaveManager.Load();
            return Ok(action, "Triggered SaveManager.Load()");
        }

        private static JObject DoAutosaveNow(string action)
        {
            string block = AutosaveHelper.GetManualSaveBlockReason();
            if (!string.IsNullOrEmpty(block))
            {
                return Fail(action, "Manual save blocked: " + block);
            }
            string result = AutosaveHelper.BeginManualSave();
            if (!string.IsNullOrEmpty(result))
            {
                return Fail(action, "BeginManualSave returned block: " + result);
            }
            return Ok(action, "Triggered manual save via AutosaveHelper");
        }

        private static JObject DoQuitToMenu(string action)
        {
            if (GameOverUIManager.Instance != null && GameOverUIManager.Instance.IsShowing)
            {
                GameOverUIManager.Instance.GoToMainMenu();
                return Ok(action, "Returned to main menu from GameOver");
            }
            if (StoreUIManager.Instance != null && StoreUIManager.Instance.escapeUIManager != null)
            {
                StoreUIManager.Instance.escapeUIManager.LeaveToMainMenu();
                return Ok(action, "Returned to main menu via EscapeUIManager");
            }
            return Fail(action, "Neither EscapeUIManager nor GameOverUIManager is available");
        }

        private static JObject Ok(string action, string message, JObject data = null)
        {
            var res = new JObject
            {
                ["ok"] = true,
                ["action"] = action,
                ["message"] = message
            };
            if (data != null) res["data"] = data;
            return res;
        }

        private static JObject Fail(string action, string error)
        {
            return new JObject
            {
                ["ok"] = false,
                ["action"] = action,
                ["error"] = error
            };
        }
    }
}
