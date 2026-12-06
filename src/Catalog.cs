using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using UnityEngine;

namespace CreatorUnlock
{
    // Every item we can find: the SoD stores + chest/bundle contents + the user's own ID list.
    // SoDOff has no bulk GetItems, so: GetStore per store, everything else one by one through GetItemData.
    // Loaded once per game session, the first time the creator opens.
    public class Catalog : MonoBehaviour
    {
        private static Catalog _inst;

        // School of Dragons stores from SoDOff's store.xml
        private static readonly int[] SodStoreIDs = { 85, 90, 91, 92, 93, 94, 95, 102, 104, 105, 145, 161 };
        private static readonly HashSet<string> FollowRelations = new HashSet<string> { "Prize", "GroupPrize", "Bundle", "GroupChild", "UserSelection" };
        private const float Timeout = 30f;
        private const int SingleParallel = 12;

        private readonly Dictionary<int, ItemData> _items = new Dictionary<int, ItemData>();
        private readonly Dictionary<int, List<ItemData>> _byCat = new Dictionary<int, List<ItemData>>();
        private readonly HashSet<int> _asked = new HashSet<int>();    // IDs we already asked for
        private readonly HashSet<int> _related = new HashSet<int>();  // IDs pointed to by chests/bundles

        private bool _started, _loading;
        private int _done, _total;
        private float _lastProgress;

        public static string ExtraFile { get { return Path.Combine(Path.Combine(Paths.ConfigPath, "CreatorUnlock"), "extra_items.txt"); } }

        private void Awake() { _inst = this; }

        public static void EnsureLoading()
        {
            if (_inst == null || _inst._started) return;
            _inst._started = true;
            _inst.StartCoroutine(_inst.LoadRoutine());
        }

        public static IEnumerable<ItemData> ForCategories(int[] cats)
        {
            if (_inst == null) yield break;
            var seen = new HashSet<int>();
            foreach (int c in cats)
            {
                List<ItemData> list;
                if (!_inst._byCat.TryGetValue(c, out list)) continue;
                foreach (ItemData it in list)
                    if (seen.Add(it.ItemID)) yield return it;
            }
        }

        private void Add(ItemData item)
        {
            if (item == null || item.ItemID <= 0) return;
            _asked.Add(item.ItemID);
            if (item.Relationship != null)
                foreach (ItemDataRelationship r in item.Relationship)
                    if (r != null && r.Type != null && FollowRelations.Contains(r.Type)) _related.Add(r.ItemId);

            if (_items.ContainsKey(item.ItemID)) return;
            _items[item.ItemID] = item;
            if (item.Category == null) return;
            foreach (ItemDataCategory c in item.Category)
            {
                if (c == null) continue;
                List<ItemData> list;
                if (!_byCat.TryGetValue(c.CategoryId, out list)) _byCat[c.CategoryId] = list = new List<ItemData>();
                list.Add(item);
            }
        }

        private IEnumerator LoadRoutine()
        {
            _loading = true;
            _lastProgress = Time.realtimeSinceStartup;
            Plugin.Log.LogInfo("Loading item list for the character creator");

            // 1) stores - one per request, an unknown store ID fails the whole request
            int pending = 0;
            foreach (int storeId in SodStoreIDs)
            {
                pending++;
                _total++;
                RequestStore(storeId, arr =>
                {
                    if (arr != null) foreach (ItemData it in arr) Add(it);
                    pending--;
                    _done++;
                    _lastProgress = Time.realtimeSinceStartup;
                });
            }
            while (pending > 0 && !TimedOut()) yield return null;
            MenuPatch.RefreshOpenMenu();

            // 2) the user's own ID list
            yield return LoadSingles(ReadExtraIds());

            // 3) chest and bundle contents (up to 3 levels: chest -> bundle -> parts)
            for (int round = 0; round < 3; round++)
            {
                var missing = new List<int>();
                foreach (int id in _related) if (!_asked.Contains(id)) missing.Add(id);
                if (missing.Count == 0) break;
                yield return LoadSingles(missing);
            }

            _loading = false;
            Plugin.Log.LogInfo("Item list ready: " + _items.Count + " items in " + _byCat.Count + " categories");
            MenuPatch.RefreshOpenMenu();
        }

        private IEnumerator LoadSingles(List<int> ids)
        {
            if (ids.Count == 0) yield break;
            foreach (int id in ids) _asked.Add(id); // don't ask twice for items that don't exist
            _total += ids.Count;
            int idx = 0, flying = 0;
            _lastProgress = Time.realtimeSinceStartup;
            while ((idx < ids.Count || flying > 0) && !TimedOut())
            {
                while (idx < ids.Count && flying < SingleParallel)
                {
                    int id = ids[idx++];
                    if (_items.ContainsKey(id)) { _done++; continue; }
                    flying++;
                    RequestSingle(id, item =>
                    {
                        Add(item);
                        flying--;
                        _done++;
                        _lastProgress = Time.realtimeSinceStartup;
                    });
                }
                yield return null;
            }
        }

        private bool TimedOut()
        {
            if (Time.realtimeSinceStartup - _lastProgress < Timeout) return false;
            Plugin.Log.LogWarning("Server stopped answering, using the items loaded so far (" + _done + "/" + _total + ")");
            return true;
        }

        // Extra ID file: one entry per line. Takes the first number in the line
        // (or the column that is just a number if the line is split by "|"). Lines starting with # are skipped.
        private static List<int> ReadExtraIds()
        {
            var ids = new List<int>();
            try
            {
                string file = ExtraFile;
                if (!File.Exists(file))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    File.WriteAllText(file,
                        "# Extra item IDs for CreatorUnlock, one per line.\n" +
                        "# Anything after the number is ignored, so \"12345 Some hair\" works too.\n" +
                        "# Lines starting with # are skipped.\n");
                    return ids;
                }
                foreach (string raw in File.ReadAllLines(file))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    int id = 0;
                    if (line.IndexOf('|') >= 0)
                    {
                        foreach (string part in line.Split('|'))
                            if (int.TryParse(part.Trim(), out id) && id > 0) break;
                    }
                    else
                    {
                        int i = 0;
                        while (i < line.Length && !char.IsDigit(line[i])) i++;
                        int j = i;
                        while (j < line.Length && char.IsDigit(line[j])) j++;
                        if (j > i) int.TryParse(line.Substring(i, j - i), out id);
                    }
                    if (id > 0) ids.Add(id);
                }
                Plugin.Log.LogInfo("Read " + ids.Count + " IDs from " + Path.GetFileName(file));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Could not read extra_items.txt: " + e.Message);
            }
            return ids;
        }

        private static void RequestStore(int storeId, Action<ItemData[]> done)
        {
            WsWebService.GetStore(new[] { storeId }, delegate (WsServiceType t, WsServiceEvent ev, float prog, object obj, object ud)
            {
                if (ev != WsServiceEvent.COMPLETE && ev != WsServiceEvent.ERROR) return;
                var items = new List<ItemData>();
                GetStoreResponse resp = ev == WsServiceEvent.COMPLETE ? obj as GetStoreResponse : null;
                if (resp != null && resp.Stores != null)
                    foreach (ItemsInStoreData st in resp.Stores)
                        if (st != null && st.Items != null) items.AddRange(st.Items);
                try { done(items.ToArray()); } catch (Exception e) { Plugin.Log.LogWarning("GetStore: " + e.Message); }
            }, null);
        }

        private static void RequestSingle(int itemId, Action<ItemData> done)
        {
            WsWebService.GetItemData(itemId, delegate (WsServiceType t, WsServiceEvent ev, float prog, object obj, object ud)
            {
                if (ev != WsServiceEvent.COMPLETE && ev != WsServiceEvent.ERROR) return;
                try { done(ev == WsServiceEvent.COMPLETE ? obj as ItemData : null); } catch (Exception e) { Plugin.Log.LogWarning("GetItem: " + e.Message); }
            }, null);
        }

        private GUIStyle _style;
        private float _nextUiCheck;
        private bool _uiOpen;

        private void OnGUI()
        {
            if (!_loading || !Plugin.ShowLoadingText.Value || !Plugin.Enabled.Value) return;
            if (Time.realtimeSinceStartup >= _nextUiCheck)
            {
                _nextUiCheck = Time.realtimeSinceStartup + 0.5f;
                _uiOpen = FindObjectOfType<UiAvatarCustomization>() != null;
            }
            if (!_uiOpen) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
                _style.normal.textColor = Color.white;
            }
            string text = "Loading hidden items... " + _done + "/" + _total;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.Label(new Rect(11, 11, 400, 24), text, _style);
            GUI.color = Color.white;
            GUI.Label(new Rect(10, 10, 400, 24), text, _style);
        }
    }
}
