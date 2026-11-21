using System;
using System.Collections.Generic;
using UnityEngine;

namespace RepoCity.Run
{
    /// <summary>Resources/Contracts/contracts.json, baked by Tools/bake/contracts.mjs (JsonUtility: fields, arrays in a root).</summary>
    [Serializable]
    public class ContractManifest
    {
        public int schemaVersion;
        public string bakedAt;
        public CityContracts[] cities = new CityContracts[0];
    }

    [Serializable]
    public class CityContracts
    {
        public string slug;
        public string name;
        public ContractDef[] contracts = new ContractDef[0];
    }

    /// <summary>A routine repair: fix one of a repo's real open issues in its tower in that city, for 2 memory units.</summary>
    [Serializable]
    public class ContractDef
    {
        public string id;
        public string repo;
        public string issue;
        public string objective;
        public int units;
        public int difficulty;
    }

    /// <summary>
    /// A contract taken on a run. After the pattern of ashblue/unity-quest-journal's QuestInstance (MIT): the
    /// definition stays data, the instance tracks progress, and completing it happens exactly once.
    /// </summary>
    public sealed class ContractInstance
    {
        public readonly ContractDef Def;
        public bool Complete { get; private set; }

        public ContractInstance(ContractDef def) { Def = def; }

        /// <summary>A repair in this contract's repo completes it, the first time only.</summary>
        public bool TryComplete(string repoId)
        {
            if (Complete || repoId != Def.repo) return false;
            Complete = true;
            return true;
        }
    }

    /// <summary>The baked contracts, and the rule for which ones a run gets.</summary>
    public static class ContractBook
    {
        /// <summary>The drill gets one contract; a full run up to three (the brief caps active contracts to keep the HUD clear).</summary>
        public const int DrillContracts = 1, RunContracts = 3;

        static ContractManifest manifest;

        public static ContractManifest Manifest
        {
            get
            {
                if (manifest == null)
                {
                    var asset = Resources.Load<TextAsset>("Contracts/contracts");
                    manifest = asset != null ? JsonUtility.FromJson<ContractManifest>(asset.text) : null;
                    manifest ??= new ContractManifest();
                    manifest.cities ??= new CityContracts[0];
                }
                return manifest;
            }
        }

        public static CityContracts For(string slug) => Array.Find(Manifest.cities, c => c.slug == slug);

        /// <summary>
        /// The contracts for a run: of this city's baked contracts, the ones whose repo is still worth repairing
        /// (available says so: a tower here, an open bug left), nearest to "from" first when given, otherwise in the
        /// baked order. Repos within "skip" meters of "from" are left out, so a contract is never the door Repo Man
        /// comes out of.
        /// </summary>
        public static List<ContractDef> Pick(string slug, int count, Func<ContractDef, Vector3?> available, Vector3? from, float skip = 40f)
        {
            var picked = new List<(ContractDef def, float dist)>();
            var city = For(slug);
            if (city == null) return new List<ContractDef>();
            foreach (var def in city.contracts)
            {
                var at = available(def);
                if (at == null) continue;
                float dist = 0f;
                if (from.HasValue)
                {
                    var d = at.Value - from.Value;
                    d.y = 0f;
                    dist = d.magnitude;
                    if (dist < skip) continue;
                }
                picked.Add((def, dist));
            }
            if (from.HasValue) picked.Sort((a, b) => a.dist.CompareTo(b.dist));
            var result = new List<ContractDef>();
            for (int i = 0; i < picked.Count && result.Count < count; i++) result.Add(picked[i].def);
            return result;
        }

        /// <summary>Text for the HUD and menus: "fix a bug in owner/repo".</summary>
        public static string Describe(ContractDef def) => $"fix a bug in {def.repo}";
    }
}
