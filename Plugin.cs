using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;

namespace InfiniteCrates
{
    [BepInPlugin("InfiniteCrates", "Infinite Crates", "0.1.0")]
    public class Plugin : BasePlugin
    {
        internal static ManualLogSource Logger;
        internal static ConfigEntry<string> NameFilter;

        public override void Load()
        {
            Logger = Log;
            NameFilter = Config.Bind("Crates", "NameContains", "crate",
                "Containers whose item name contains this get extra pages (covers crate and double crate).");
            new Harmony("InfiniteCrates").PatchAll();
            AddComponent<PageButtons>();
            Log.LogInfo("Infinite Crates loaded.");
        }
    }

    // Page 1 is the crate's normal slots 0-99. Page N is parked at 1000 + (N-2)*100
    // inside the same crate, and swapped into 0-99 while you look at it.
    internal static class Pages
    {
        const int Span = 100, Base = 1000;
        const int MaxPage = (int.MaxValue - Base - (Span - 1)) / Span + 2;
        internal static string OpeningName = "";
        internal static BasketContents Crate;
        internal static int Page = 1;
        static int _saveDepth;
        static bool _closePending;

        static void Swap(int page)
        {
            if (Crate == null || page <= 1) return;
            int start = Base + (page - 2) * Span;
            for (int i = 0; i < Span; i++)
            {
                var a = Crate[i];
                var b = Crate[start + i];
                Crate[i] = b;
                Crate[start + i] = a;
            }
        }

        internal static void Show(int page)
        {
            page = Math.Max(1, Math.Min(MaxPage, page));
            if (Crate == null || _saveDepth != 0 || page == Page) return;
            Swap(Page);
            Swap(page);
            Page = page;
            var inv = inventory_ctr.Instance;
            if (inv != null) inv.RedrawContainerSlots();
        }

        internal static void Close()
        {
            if (_saveDepth != 0)
            {
                _closePending = true;
                return;
            }
            if (Crate != null) Swap(Page);
            Reset();
        }

        static void Reset()
        {
            Page = 1;
            Crate = null;
            OpeningName = "";
            _closePending = false;
        }

        internal static bool BeforeSave(BasketContents c)
        {
            if (Crate == null || c == null || c.Pointer != Crate.Pointer) return false;
            if (_saveDepth == 0) Swap(Page);
            _saveDepth++;
            return true;
        }

        internal static void AfterSave(bool tracked)
        {
            if (!tracked || _saveDepth == 0) return;
            if (--_saveDepth != 0) return;
            if (_closePending) Reset();
            else Swap(Page);
        }
    }

    public class PageButtons : MonoBehaviour
    {
        public PageButtons(IntPtr ptr) : base(ptr) { }

        void Update()
        {
            if (Pages.Crate == null) return;
            var inv = inventory_ctr.Instance;
            if (inv == null || inv.curr_container == null || inv.curr_container.Pointer != Pages.Crate.Pointer)
                Pages.Close();
        }

        void OnGUI()
        {
            if (Pages.Crate == null) return;
            float u = Screen.height / 12f;
            float x = Screen.width / 2f - u * 2.5f;
            if (GUI.Button(new Rect(x, 4, u * 1.5f, u), "<")) Pages.Show(Pages.Page - 1);
            GUI.Box(new Rect(x + u * 1.5f, 4, u * 2f, u), "PAGE " + Pages.Page);
            if (GUI.Button(new Rect(x + u * 3.5f, 4, u * 1.5f, u), ">")) Pages.Show(Pages.Page + 1);
        }
    }

    [HarmonyPatch(typeof(inventory_ctr), "TryOpenWorldContainer")]
    static class TryOpenPatch
    {
        static void Prefix(InventoryItem container_item)
        {
            Pages.Close();
            Pages.OpeningName = container_item != null ? container_item.item_name ?? "" : "";
            Plugin.Logger.LogInfo("Opening container: '" + Pages.OpeningName + "'");
        }
    }

    [HarmonyPatch(typeof(inventory_ctr), "SucceedOpenWorldContainer")]
    static class OpenedPatch
    {
        static void Postfix(BasketContents contents)
        {
            if (Pages.OpeningName.IndexOf(Plugin.NameFilter.Value, StringComparison.OrdinalIgnoreCase) < 0) return;
            Pages.Crate = contents;
            Pages.Page = 1;
        }
    }

    [HarmonyPatch(typeof(WindowControl), "CloseMiniwindow")]
    static class ClosePatch
    {
        static void Prefix() => Pages.Close();
    }

    [HarmonyPatch(typeof(GameServerSender), "SendCloseBasket")]
    static class SendClosePatch
    {
        static void Prefix() => Pages.Close();
    }

    [HarmonyPatch(typeof(BasketContents), "SaveToAllAsContainer")]
    static class SavePatch
    {
        static void Prefix(BasketContents __instance, out bool __state) =>
            __state = Pages.BeforeSave(__instance);
        static Exception Finalizer(bool __state, Exception __exception)
        {
            Pages.AfterSave(__state);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(BasketContents), "SaveAll")]
    static class SaveAllPatch
    {
        static void Prefix(BasketContents __instance, out bool __state) =>
            __state = Pages.BeforeSave(__instance);
        static Exception Finalizer(bool __state, Exception __exception)
        {
            Pages.AfterSave(__state);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(BasketContents), "Pack")]
    static class PackPatch
    {
        static void Prefix(BasketContents __instance, out bool __state) =>
            __state = Pages.BeforeSave(__instance);
        static Exception Finalizer(bool __state, Exception __exception)
        {
            Pages.AfterSave(__state);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(BasketContents), "SaveAllAsInventory")]
    static class SaveAllAsInventoryPatch
    {
        static void Prefix(BasketContents __instance, out bool __state) =>
            __state = Pages.BeforeSave(__instance);
        static Exception Finalizer(bool __state, Exception __exception)
        {
            Pages.AfterSave(__state);
            return __exception;
        }
    }
}
