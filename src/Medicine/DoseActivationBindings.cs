using System;
using System.Runtime.CompilerServices;
using DoseCheck = System.Func<GameItem, GameInventory, SlotMarker, bool>;
using DoseAction = System.Action<GameItem, GameInventory, SlotMarker>;

namespace MedicineCraftingbyKuon
{
    internal sealed class DoseActivationBindings
    {
        private static readonly ConditionalWeakTable<GameItem, DoseActivationBindings> bindings = new();
        private readonly Func<GameItem, bool> applies, eligible;
        private readonly Action<GameItem> treatment;
        private readonly string nativeInitializer;
        private DoseCheck can, may, previousCan, previousMay;
        private DoseAction activate, previousActivate;
        private bool live = true, activating, treated, unknownAction, warned;
        private long activationNumber;

        private DoseActivationBindings(Func<GameItem, bool> applies, Func<GameItem, bool> eligible,
            Action<GameItem> treatment, string nativeInitializer)
        {
            this.applies = applies;
            this.eligible = eligible;
            this.treatment = treatment;
            this.nativeInitializer = nativeInitializer;
        }

        internal static bool IsBound(GameItem item) => bindings.TryGetValue(item, out _);

        internal static void Bind(GameItem item, Func<GameItem, bool> applies, Func<GameItem, bool> eligible,
            Action<GameItem> treatment, string nativeInitializer)
        {
            if (bindings.TryGetValue(item, out var controls) && controls.nativeInitializer != nativeInitializer)
            {
                controls.Detach(item);
                bindings.Remove(item);
                controls = null;
            }
            if (controls == null)
            {
                controls = new DoseActivationBindings(applies, eligible, treatment, nativeInitializer);
                bindings.Add(item, controls);
            }
            controls.Attach(item);
        }

        private bool Handles(GameItem item) => live && Entry.Enabled && applies(item);

        private void Attach(GameItem item)
        {
            if (can == null || item.canActivateSlotItemFunc != can)
            {
                var current = item.canActivateSlotItemFunc;
                previousCan = RestoreChain(current, can, previousCan);
                item.canActivateSlotItemFunc = can = WrapCheck(current);
            }
            if (may == null || item.mayActivateSlotItemFunc != may)
            {
                var current = item.mayActivateSlotItemFunc;
                previousMay = RestoreChain(current, may, previousMay);
                item.mayActivateSlotItemFunc = may = WrapCheck(current);
            }
            if (activate != null && item.onActivateSlotItemFunc == activate) return;
            var action = item.onActivateSlotItemFunc;
            previousActivate = RestoreChain(action, activate, previousActivate);
            item.onActivateSlotItemFunc = activate = WrapAction(action);
        }

        private DoseCheck WrapCheck(DoseCheck previous)
        {
            var checks = previous?.GetInvocationList();
            return (item, inventory, slot) => {
                bool managed = Handles(item);
                if (managed && (unknownAction || !eligible(item))) return false;
                // The host ORs callbacks on ordinary items. A managed dose must also respect each veto.
                bool result = managed;
                if (checks != null)
                    foreach (DoseCheck check in checks)
                    {
                        bool value = check(item, inventory, slot);
                        result = managed ? result & value : result | value;
                    }
                return result;
            };
        }

        private bool IsNativeTreatment(Delegate action) =>
            action.Method.DeclaringType?.DeclaringType == typeof(ConsumableHelper) &&
            action.Method.Name.StartsWith("<" + nativeInitializer + ">", StringComparison.Ordinal);

        private DoseAction WrapAction(DoseAction previous)
        {
            var actions = previous?.GetInvocationList();
            bool hasNative = actions != null && Array.Exists(actions, IsNativeTreatment);
            // Complete replacements may spend the stack themselves. Only a visible native action
            // or an identifiable installed action gives the binding a treatment it can replace.
            bool containsOurTreatment = !unknownAction && activate != null && actions != null &&
                Array.IndexOf(actions, activate) >= 0;
            bool opaque = actions != null && !hasNative && !containsOurTreatment;
            unknownAction = opaque;
            long lastCall = -1;
            return (item, inventory, slot) => {
                if (!Handles(item)) { previous?.Invoke(item, inventory, slot); return; }
                if (opaque)
                {
                    if (!warned)
                    {
                        warned = true;
                        Entry.Warn("Unrecognized activation action for " + nativeInitializer + "; managed use is unavailable.");
                    }
                    return;
                }
                bool outer = !activating;
                if (outer)
                {
                    if (!eligible(item) || !Allows(item.canActivateSlotItemFunc, item, inventory, slot) ||
                        !Allows(item.mayActivateSlotItemFunc, item, inventory, slot)) return;
                    activating = true;
                    treated = false;
                    activationNumber++;
                }
                if (lastCall == activationNumber) return;
                lastCall = activationNumber;
                try
                {
                    if (actions == null) TreatOnce(item);
                    else foreach (DoseAction action in actions)
                    {
                        if (IsNativeTreatment(action)) TreatOnce(item);
                        else action(item, inventory, slot);
                    }
                }
                finally { if (outer) activating = false; }
            };
        }

        private static bool Allows(DoseCheck check, GameItem item, GameInventory inventory, SlotMarker slot)
        {
            if (check == null) return false;
            foreach (DoseCheck callback in check.GetInvocationList())
                if (!callback(item, inventory, slot)) return false;
            return true;
        }

        private void TreatOnce(GameItem item)
        {
            if (treated) return;
            treated = true;
            treatment(item);
        }

        private void Detach(GameItem item)
        {
            live = false;
            item.canActivateSlotItemFunc = RestoreChain(item.canActivateSlotItemFunc, can, previousCan);
            item.mayActivateSlotItemFunc = RestoreChain(item.mayActivateSlotItemFunc, may, previousMay);
            item.onActivateSlotItemFunc = RestoreChain(item.onActivateSlotItemFunc, activate, previousActivate);
        }

        // A third party can append to a published delegate without replacing it. Remove only
        // our recognizable entries and keep the order and identities of the remaining callbacks.
        private static T RestoreChain<T>(T current, T installed, T original) where T : Delegate
        {
            if (current == null || installed == null) return current;
            if (current.Equals(installed)) return original;
            var entries = current.GetInvocationList();
            if (Array.IndexOf(entries, installed) < 0) return current;
            Delegate result = null;
            bool restored = false;
            foreach (var entry in entries)
            {
                if (!entry.Equals(installed)) result = Delegate.Combine(result, entry);
                else if (!restored)
                {
                    result = Delegate.Combine(result, original);
                    restored = true;
                }
            }
            return (T)result;
        }

        internal static void Reset()
        {
            foreach (var pair in bindings) pair.Value.Detach(pair.Key);
            bindings.Clear();
        }
    }
}

