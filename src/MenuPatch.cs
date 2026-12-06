using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace CreatorUnlock
{
    // The creator menu (UiAvatarCustomizationMenu) builds its list from mDBItemList in KAUISelectMenu.FinishMenuItems:
    // store items (_StoreIDs) + inventory + _LoadItemIdList. Right before that we add the catalog items
    // that match the current tab's categories. The game still does the gender filter (CanAddItemToMenu) and icons.
    [HarmonyPatch]
    internal static class MenuPatch
    {
        private static readonly AccessTools.FieldRef<KAUISelectMenu, bool> Finalized =
            AccessTools.FieldRefAccess<KAUISelectMenu, bool>("mFinalized");
        private static readonly AccessTools.FieldRef<KAUISelectMenu, int[]> CategoryIDs =
            AccessTools.FieldRefAccess<KAUISelectMenu, int[]>("mCategoryIDs");
        private static readonly AccessTools.FieldRef<UiAvatarCustomizationMenu, UiAvatarCustomization> UiRef =
            AccessTools.FieldRefAccess<UiAvatarCustomizationMenu, UiAvatarCustomization>("mUiCustomization");

        private static readonly FieldInfo DBListField = AccessTools.Field(typeof(KAUISelectMenu), "mDBItemList");
        private static readonly Type DBItemType = AccessTools.Inner(typeof(KAUISelectMenu), "DBItem");
        private static readonly ConstructorInfo DBItemCtor = AccessTools.Constructor(DBItemType, new[] { typeof(ItemData), typeof(int) });
        private static readonly FieldInfo DBItemItem = AccessTools.Field(DBItemType, "_Item");
        private static readonly MethodInfo ChangeCategoryM =
            AccessTools.Method(typeof(KAUISelectMenu), "ChangeCategory", new[] { typeof(int[]), typeof(bool) });

        // last creator menu - refreshed when the catalog finishes loading
        private static WeakReference _lastMenu;

        [HarmonyPatch(typeof(KAUISelectMenu), "FinishMenuItems")]
        [HarmonyPrefix]
        private static void FinishMenuItemsPre(KAUISelectMenu __instance)
        {
            try
            {
                UiAvatarCustomizationMenu menu = __instance as UiAvatarCustomizationMenu;
                if (menu == null || !Plugin.Enabled.Value || Finalized(menu)) return;
                if (!Applies(menu)) return;

                int[] cats = CategoryIDs(menu);
                if (cats == null || cats.Length == 0) return;

                _lastMenu = new WeakReference(menu);
                Catalog.EnsureLoading();

                IList list = DBListField.GetValue(menu) as IList;
                if (list == null) return;

                var have = new HashSet<int>();
                foreach (object db in list)
                {
                    ItemData it = DBItemItem.GetValue(db) as ItemData;
                    if (it != null) have.Add(it.ItemID);
                }

                int added = 0;
                foreach (ItemData item in Catalog.ForCategories(cats))
                {
                    if (!have.Add(item.ItemID)) continue;
                    list.Add(DBItemCtor.Invoke(new object[] { item, 1 }));
                    added++;
                }
                if (added > 0)
                    Plugin.Log.LogDebug("Added " + added + " hidden items to categories " + string.Join(",", Array.ConvertAll(cats, c => c.ToString())));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("FinishMenuItems: " + e);
            }
        }

        private static bool Applies(UiAvatarCustomizationMenu menu)
        {
            UiAvatarCustomization ui = UiRef(menu);
            if (ui == null) return false;
            if (ui.pIsBattleReady) return false; // battle-ready tab is armor with stats, leave it alone
            if (Plugin.NewProfileOnly.Value && !ui.pIsNewProfile) return false;
            if (!Plugin.IncludeClothes.Value && !IsAvatarTab(ui)) return false;
            return true;
        }

        private static bool IsAvatarTab(UiAvatarCustomization ui)
        {
            try
            {
                int avatarTab = Traverse.Create(ui).Field("AvatarTabIndex").GetValue<int>();
                return ui.pKAUiSelectTabMenu != null && ui.pKAUiSelectTabMenu.GetSelectedItemIndex() == avatarTab;
            }
            catch { return true; }
        }

        // After the catalog loads, reload the open tab so the new items show up
        public static void RefreshOpenMenu()
        {
            try
            {
                UiAvatarCustomizationMenu menu = _lastMenu != null ? _lastMenu.Target as UiAvatarCustomizationMenu : null;
                if (menu == null || !menu || !menu.gameObject.activeInHierarchy || !Applies(menu)) return;
                int[] cats = CategoryIDs(menu);
                if (cats == null || cats.Length == 0) return;
                ChangeCategoryM.Invoke(menu, new object[] { cats, true }); // virtual call - lands in the avatar menu's override
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Menu refresh: " + e.Message);
            }
        }
    }
}
