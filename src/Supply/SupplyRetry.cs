using System;
using UnityEngine;

namespace MedicineCraftingbyKuon
{
    internal static class SupplyRetry
    {
        private static Coroutine retry;
        private static int retryVersion;
        internal static bool DoctorGuidePending;
        internal static void LeavingAfterhour(string _) => CancelRetry();

        internal static void CancelRetry()
        {
            retryVersion++;
            if (retry != null) ModHelper.StopCoroutine(Entry.Id, retry);
            retry = null;
            DoctorGuidePending = false;
        }

        internal static void RetryWhenSpaceOpens(Action attempt)
        {
            if (retry != null) return;
            // A callback already dispatched by Unity may outlive cancellation or a slot change.
            int version = retryVersion;
            retry = ModHelper.Delay(Entry.Id, 0.5f, () =>
            {
                if (version != retryVersion) return;
                retry = null;
                if (SupplyCounterAdapter.Active) attempt();
            });
        }

    }
}
