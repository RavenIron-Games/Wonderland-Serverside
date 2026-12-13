// WLStoreTest (Wonderland 1.13.1): the width-safe container load, inside a headless dedicated server.
//   O1  a blob written 6 wide, read with a 4-wide grid (Away from Home's Keeper Stone after StoreWidth 6 -> 4): every stack kept
//   O2  ... and through Save and a second read every stack is still there, each at its own column
//   O3  on that read a NEW stack lands inside the asked width (x < 4); an outer partial stack is topped up first
//   O4  an ordinary chest whose blob is wider than its template: after one overflow pass every unit is accounted for
//       (in the chest + in the sibling chest + in the item cache = what was stored); before 1.13.1 the outer columns were deleted
//   O5  a container whose size its own mod owns (AFH_KeeperStone) is never "overflowing": its outer stacks stay where they are
//   O6  AliceLinkCraftCheated: a fresh config gets the 1.13.1 default (on) and a cheated stack is taken; a config saved by 1.13.0 with
//       it off (server-smoke.ps1 -OldConfig, env WLST_EXPECT_CHEATED=false) keeps off, and a cheated stack is refused ("cheated")
// Results: $WLST_OUT\results.tsv (status, id, what, detail), driver.log, done.txt. Nothing runs without WLST_OUT.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using UnityEngine;
using Wonderland.Core.Data;
using Wonderland.Subsystems.Storage;

namespace WLStoreTest
{
    [BepInPlugin("wubarrk.wonderland.storetest", "WLStoreTest", "1.13.1")]
    [BepInDependency("wubarrk.wonderland", BepInDependency.DependencyFlags.SoftDependency)]
    public class Driver : BaseUnityPlugin
    {
        static string Out;
        static readonly List<string> Rows = new List<string>();

        void Awake()
        {
            Out = Environment.GetEnvironmentVariable("WLST_OUT");
            if (string.IsNullOrEmpty(Out)) return;
            Directory.CreateDirectory(Out);
            StartCoroutine(Run());
        }

        static void Log(string s)
        {
            Debug.Log("[WLStoreTest] " + s);
            File.AppendAllText(Path.Combine(Out, "driver.log"), DateTime.Now.ToString("HH:mm:ss ") + s + "\n");
        }

        static void Result(string status, string id, string what, string detail)
        {
            Rows.Add($"{status}\t{id}\t{what}\t{detail.Replace('\t', ' ').Replace('\n', ' ')}");
            Log($"{status} {id} {what} :: {detail}");
        }

        static void Check(string id, string what, bool ok, string detail) => Result(ok ? "PASS" : "FAIL", id, what, detail);

        IEnumerator Run()
        {
            float t0 = Time.realtimeSinceStartup;
            while (!(ZNetScene.instance != null && ZDOMan.instance != null && ObjectDB.instance != null && ObjectDB.instance.m_items.Count > 0)
                   && Time.realtimeSinceStartup - t0 < 300f)
            {
                yield return new WaitForSeconds(1f);
            }
            yield return new WaitForSeconds(20f); // the world is up and Wonderland's world-ready step (and its late rebuild) has run
            try { WidthSafe(); } catch (Exception ex) { Result("FAIL", "O1-O3", "the width-safe read ran", ex.ToString()); }
            try { Overflow(); } catch (Exception ex) { Result("FAIL", "O4", "the overflow pass ran", ex.ToString()); }
            try { StoneKept(); } catch (Exception ex) { Result("FAIL", "O5", "the stone check ran", ex.ToString()); }
            try { CheatedSetting(); } catch (Exception ex) { Result("FAIL", "O6", "the cheated-stack setting check ran", ex.ToString()); }
            File.WriteAllText(Path.Combine(Out, "results.tsv"), "status\tid\twhat\tdetail\n" + string.Join("\n", Rows) + "\n");
            File.WriteAllText(Path.Combine(Out, "done.txt"), $"{Rows.Count(r => r.StartsWith("PASS"))} pass, {Rows.Count(r => r.StartsWith("FAIL"))} fail of {Rows.Count}\n");
        }

        // A blob of the given width, one stack per entry (prefab, stack, x, y).
        static byte[] Blob(int width, int height, params (string prefab, int stack, int x, int y)[] items)
        {
            var inv = new Inventory("wlst", null, width, height);
            foreach (var it in items)
            {
                if (inv.AddItem(it.prefab, it.stack, 1, 0, 0L, "", new Vector2i(it.x, it.y), false) == null)
                {
                    throw new InvalidOperationException($"could not stage {it.stack} {it.prefab} at {it.x},{it.y}");
                }
            }
            var pkg = new ZPackage();
            inv.Save(pkg);
            return pkg.GetArray();
        }

        static string Describe(Inventory inv) => string.Join(", ", inv.GetAllItems().OrderBy(i => i.m_gridPos.x).ThenBy(i => i.m_gridPos.y).Select(i => $"{i.m_stack} {i.m_dropPrefab?.name ?? i.m_shared.m_name} @{i.m_gridPos.x},{i.m_gridPos.y}"));

        static void WidthSafe()
        {
            byte[] six = Blob(6, 2, ("Wood", 50, 0, 0), ("Stone", 50, 1, 0), ("Resin", 20, 2, 0), ("Flint", 20, 3, 0), ("Coal", 30, 4, 0), ("Wood", 10, 5, 1));
            Inventory narrow = ZdoInventoryIO.LoadBlob(six, 4, 2, out int widest);
            Check("O1", "a 6-wide blob read with a 4-wide grid keeps all 6 stacks", narrow.GetAllItems().Count == 6 && widest == 6 && narrow.GetWidth() == 4,
                $"{narrow.GetAllItems().Count} stacks, widest {widest}, grid {narrow.GetWidth()}x{narrow.GetHeight()}: {Describe(narrow)}");

            var pkg = new ZPackage();
            narrow.Save(pkg);
            Inventory back = ZdoInventoryIO.LoadBlob(pkg.GetArray(), 6, 2, out _);
            bool same = back.GetAllItems().Count == 6
                && back.GetAllItems().Any(i => i.m_gridPos.x == 4 && i.m_stack == 30)
                && back.GetAllItems().Any(i => i.m_gridPos.x == 5 && i.m_gridPos.y == 1 && i.m_stack == 10);
            Check("O2", "through Save and a second read every stack is still there, outer columns included", same, Describe(back));

            GameObject woodPrefab = ObjectDB.instance.GetItemPrefab("Wood");
            ItemDrop.ItemData wood = woodPrefab.GetComponent<ItemDrop>().m_itemData.Clone();
            wood.m_dropPrefab = woodPrefab;
            wood.m_stack = 5;
            bool toppedUp = narrow.AddItem(wood) && narrow.GetAllItems().Any(i => i.m_gridPos.x == 5 && i.m_stack == 15);
            GameObject bonePrefab = ObjectDB.instance.GetItemPrefab("BoneFragments");
            ItemDrop.ItemData bone = bonePrefab.GetComponent<ItemDrop>().m_itemData.Clone();
            bone.m_dropPrefab = bonePrefab;
            bone.m_stack = 5;
            string boneName = bone.m_shared.m_name;
            bool added = narrow.AddItem(bone);
            // by the shared name: the run of 2026-12-13 10:05 found it at 0,1 but matched by m_dropPrefab, which a cloned prefab item lacks
            ItemDrop.ItemData placed = narrow.GetAllItems().FirstOrDefault(i => i.m_shared.m_name == boneName);
            Check("O3", "the outer partial stack is topped up first; a new stack lands inside the asked width (x < 4)",
                toppedUp && added && placed != null && placed.m_gridPos.x < 4, Describe(narrow));
        }

        static void Overflow()
        {
            const string chestName = "piece_chest_wood";
            GameObject prefab = ZNetScene.instance.GetPrefab(chestName);
            Container template = prefab != null ? ContainerRegistry.ResolveTemplate(prefab) : null;
            if (template == null) { Result("NA", "O4", "a wood chest prefab exists", "no piece_chest_wood"); return; }
            (int w, int h) = ContainerRows.GetGridSize(prefab, template);
            Vector3 at = new Vector3(1800f, 40f, -1800f);
            int hash = chestName.GetStableHashCode();
            ZDO chest = ZDOMan.instance.CreateNewZDO(at, hash);
            ZDO sibling = ZDOMan.instance.CreateNewZDO(at + new Vector3(2f, 0f, 0f), hash);
            foreach (ZDO z in new[] { chest, sibling })
            {
                z.SetPrefab(hash);
                z.Set(ZDOVars.s_creator, 4242L);
                z.SetOwner(ZDOMan.GetSessionID());
            }
            // the chest stores two columns beyond its grid: 20 Wood at x = w, 20 Stone at x = w + 1, and 10 Resin inside
            chest.Set(ZDOVars.s_items, Blob(w + 2, h, ("Resin", 10, 0, 0), ("Wood", 20, w, 0), ("Stone", 20, w + 1, 0)));
            sibling.Set(ZDOVars.s_items, Blob(w, h));
            var before = new Dictionary<string, int> { ["$item_wood"] = 20, ["$item_stone"] = 20, ["$item_resin"] = 10 };
            int cacheBefore = ItemCache.GetSummary(at, 30f).totalQuantity;

            Inventory inv = ZdoInventoryIO.Load(chest, w, h);
            int loaded = inv?.GetAllItems().Count ?? -1;
            bool changed = GridGrowth.EnforceOverflow(chest, inv, prefab, template, 10f, out bool _, out ZDO _);
            if (changed) ZdoInventoryIO.Save(chest, inv);

            Inventory inChest = ZdoInventoryIO.LoadBlob(chest.GetByteArray(ZDOVars.s_items), w, h, out int widestAfter);
            Inventory inSibling = ZdoInventoryIO.LoadBlob(sibling.GetByteArray(ZDOVars.s_items), w, h, out _);
            int cacheAfter = ItemCache.GetSummary(at, 30f).totalQuantity;
            int total = inChest.GetAllItems().Sum(i => i.m_stack) + inSibling.GetAllItems().Sum(i => i.m_stack) + (cacheAfter - cacheBefore);
            int want = before.Values.Sum();
            Check("O4", $"a {w}-wide chest storing columns {w} and {w + 1}: all 3 stacks loaded, and after the overflow pass chest + sibling + cache = {want}",
                loaded == 3 && changed && total == want && widestAfter <= w,
                $"loaded {loaded} stacks, pass changed {changed}; chest [{Describe(inChest)}] widest {widestAfter}; sibling [{Describe(inSibling)}]; cache +{cacheAfter - cacheBefore}; total {total} of {want}");
            ZDOMan.instance.DestroyZDO(chest);
            ZDOMan.instance.DestroyZDO(sibling);
        }

        static void CheatedSetting()
        {
            bool expect = !string.Equals(Environment.GetEnvironmentVariable("WLST_EXPECT_CHEATED"), "false", StringComparison.OrdinalIgnoreCase);
            bool value = Wonderland.Core.WonderlandConfig.AliceLinkCraftCheated?.Value == true;
            GameObject prefab = ObjectDB.instance.GetItemPrefab("Thistle");
            ItemDrop.ItemData thistle = prefab.GetComponent<ItemDrop>().m_itemData.Clone();
            thistle.m_dropPrefab = prefab;
            thistle.m_stack = 20;
            thistle.m_cheated = true;
            string why = Wonderland.Subsystems.Companion.CompanionCrafting.Refusal(thistle);
            string label = expect ? "a fresh config: AliceLinkCraftCheated is on (the 1.13.1 default) and a cheated thistle stack is taken"
                                  : "a 1.13.0 config with AliceLinkCraftCheated = false keeps it off, and a cheated thistle stack is refused";
            Check("O6", label, value == expect && (expect ? why == null : why == "cheated"), $"setting {value}, expected {expect}; the rule says {(why ?? "take it")}");
        }

        static void StoneKept()
        {
            // A stand-in named like the stone: GridGrowth decides by the prefab's name (ContainerRows.IsSizeOwnedElsewhere).
            var stone = new GameObject("AFH_KeeperStone");
            var child = new GameObject("AFH_Store");
            child.SetActive(false);
            child.transform.SetParent(stone.transform);
            Container template = child.AddComponent<Container>();
            template.m_width = 4;
            template.m_height = 2;
            Inventory inv = ZdoInventoryIO.LoadBlob(Blob(6, 2, ("Wood", 10, 5, 0)), 4, 2, out _);
            bool overflow = GridGrowth.HasOverflow(inv, stone, template);
            Check("O5", "a store 6 wide with a 4-wide template is not 'overflowing': its mod owns that width", !overflow && ContainerRows.IsSizeOwnedElsewhere("AFH_KeeperStone"), $"HasOverflow {overflow}");
            UnityEngine.Object.Destroy(stone);
        }
    }
}
