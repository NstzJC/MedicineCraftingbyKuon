using System;
using System.Collections.Generic;

namespace MedicineCraftingbyKuon
{
    internal static partial class MachineMotion
    {
        // ModConfig validates a stored string against Choices before returning from Define.
        static partial void AppendLegacyChoices(List<string> choices) =>
            choices.AddRange(new[] {
                "常态播放 / Always", "操作时播放 / On Use", "静态贴图 / Static", "跟随原版动画 / Follow Vanilla",
                "常态播放", "成功操作时播放", "静态贴图", "跟随原版机器运行动画"
            });

        static partial void ReadLegacyMode(string raw, ref int index)
        {
            int position = Array.IndexOf(ModeChoices, raw, 4);
            if (position >= 4) index = (position - 4) % 4;
        }
    }
}
