using UnityEngine;

namespace MedicineCraftingbyKuon
{
    internal sealed class ExpansionTick : MonoBehaviour
    {
        private void Update()
        {
            if (!Entry.Enabled) return;
            if (MachineMotion.NeedsUpdate) MachineMotion.Tick();
            IsotopeHighlights.Tick();
        }

    }
}
