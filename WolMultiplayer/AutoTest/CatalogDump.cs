#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine.SceneManagement;

namespace WolMultiplayer.AutoTest
{
    // catalog-dump (run with -Instances 1): writes the ids that only the running game knows to
    // BepInEx/wol-recordings/catalog-runtime.tsv (kind, id). The harness keeps that folder with the
    // run, and tools/Catalog merges it into autotest-runs/catalog/catalog.tsv.
    // The ids are game data: never commit them.
    [Scenario("catalog-dump")]
    internal sealed class CatalogDump : IAutoTestScenario
    {
        private const float WizardTimeoutSec = 90f;
        private const float SettleSec = 3f;

        private readonly IScenarioHost _host;
        private readonly F4HostBootstrapper _boot;
        private float _start = -1f;
        private float _readyAt = -1f;
        private bool _done;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public CatalogDump(IScenarioHost host)
        {
            _host = host;
            _boot = new F4HostBootstrapper(host, "catalog-wizard");
        }

        public void Tick(float now)
        {
            if (_done) return;
            if (!_host.IsHostRole) // a second instance has nothing to add
            {
                _host.Pass("catalog-host-only", "the host writes the catalog");
                Finish();
                return;
            }
            if (_start < 0f) _start = now;

            var status = _boot.Pump(now);
            if (status == F4HostBootstrapper.Status.Failed)
            {
                Finish();
                return;
            }

            // The skill table belongs to a wizard and is filled when the wizard starts.
            var players = GameController.playerScripts;
            bool ready = status == F4HostBootstrapper.Status.WizardSpawned && !LoadingScreen.loading
                && players != null && players.Length > 0 && players[0] != null && players[0].skillsDict.Count > 0;
            if (!ready)
            {
                _readyAt = -1f;
                if (now - _start > WizardTimeoutSec)
                {
                    _host.Fail("catalog-wizard", $"no wizard with skills within {WizardTimeoutSec}s");
                    Finish();
                }
                return;
            }
            if (_readyAt < 0f) _readyAt = now;
            if (now - _readyAt < SettleSec) return;

            try { Dump(players![0]); }
            catch (Exception e) { _host.Fail("catalog-written", $"threw {e}"); }
            Finish();
        }

        private void Finish()
        {
            _done = true;
            _host.Finish();
        }

        private void Dump(Player wizard)
        {
            var rows = new List<string>();
            Add(rows, "skill", wizard.skillsDict.Keys.ToArray());
            Add(rows, "item", LootManager.completeItemDict.Keys.ToArray());
            Add(rows, "outfit", Outfit.OutfitList.Select(o => o.outfitID));

            var enemies = Enemy.EnemyPrefabObjects;
            var missing = enemies.Where(e => e.Value == null).Select(e => e.Key).ToArray();
            if (missing.Length > 0) _host.Note("catalog-enemy-no-prefab", string.Join(",", missing));
            Add(rows, "enemy", enemies.Where(e => e.Value != null).Select(e => e.Key));

            Add(rows, "scene", Enumerable.Range(0, SceneManager.sceneCountInBuildSettings)
                .Select(i => Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(i))));
            Add(rows, "room", RoomStub.LoadAll().Select(r => r.name));
            Add(rows, "interaction", InteractionPlan.NotInTheCode);

            string folder = Path.Combine(BepInEx.Paths.BepInExRootPath, "wol-recordings");
            Directory.CreateDirectory(folder);
            File.WriteAllLines(Path.Combine(folder, "catalog-runtime.tsv"), rows.ToArray());
            _host.Pass("catalog-written", $"{rows.Count} ids");
        }

        // An empty table means the game was asked too early or in the wrong way.
        private void Add(List<string> rows, string kind, IEnumerable<string> ids)
        {
            var unique = ids.Where(id => !string.IsNullOrEmpty(id)).Distinct().ToArray();
            if (unique.Length == 0) _host.Fail("catalog-" + kind, "no ids");
            else _host.Note("catalog-count", $"{kind}={unique.Length}");
            rows.AddRange(unique.Select(id => kind + "\t" + id));
        }
    }
}
#endif
