using System.Collections;
using NUnit.Framework;
using ScheduleI.Core;
using ScheduleI.Phone;
using ScheduleI.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ScheduleI.Tests.PlayMode
{
    public class MainCityStartupTests
    {
        [UnityTest]
        public IEnumerator MainCityLoadsPhoneAppsAndSpecialNpcDialogue()
        {
            const string scenePath = "Assets/_Project/Scenes/MainCity.unity";
            Assert.That(SceneUtility.GetBuildIndexByScenePath(scenePath), Is.GreaterThanOrEqualTo(0));
            yield return SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Single);
            yield return null;

            var registry = GameDataRegistry.Instance;
            var phone = PhoneOSController.Instance;
            var dialogue = SpecialNPCDialogueUI.Instance;
            var catalog = ScheduleIAssetCatalog.Instance;
            Assert.That(registry, Is.Not.Null);
            Assert.That(phone, Is.Not.Null);
            Assert.That(dialogue, Is.Not.Null);
            Assert.That(catalog, Is.Not.Null);
            Assert.That(registry.IsLoaded, Is.True);
            Assert.That(phone.RegisteredApps.Count, Is.EqualTo(25));
            Assert.That(phone.GetApp("app_bank"), Is.TypeOf<BankApp>());

            var cases = new[]
            {
                (Npc: "npc_fixer_hung", Theme: "dark_underground_terminal"),
                (Npc: "npc_boss_mafia", Theme: "velvet_gold_ledger"),
                (Npc: "npc_story_mentor", Theme: "cinematic_story_dialogue")
            };

            foreach (var testCase in cases)
            {
                Assert.That(dialogue.OpenForNpc(testCase.Npc), Is.True, testCase.Npc);
                try
                {
                    yield return null;
                    Assert.That(dialogue.IsOpen, Is.True, testCase.Npc);
                    Assert.That(dialogue.UsedFallbackUI, Is.False, testCase.Npc);
                    Assert.That(dialogue.ActiveThemeId, Is.EqualTo(testCase.Theme), testCase.Npc);
                    var portrait = catalog.GetIconTexture(dialogue.ActiveNpcDef.portraitIconId);
                    Assert.That(portrait, Is.Not.Null, testCase.Npc);
                    Assert.That(dialogue.ActivePortraitTexture, Is.SameAs(portrait), testCase.Npc);
                }
                finally
                {
                    dialogue.Close();
                }
            }
        }
    }
}
