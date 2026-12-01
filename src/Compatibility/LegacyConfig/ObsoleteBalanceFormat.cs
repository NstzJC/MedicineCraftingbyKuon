using System;
using Newtonsoft.Json.Linq;

namespace MedicineCraftingbyKuon
{
    internal static partial class Settings
    {
        static partial void RejectObsoleteFormat(JObject input)
        {
            if (input.Property("RecipeRevision") != null || input.Property("Recipes") != null)
                throw new ArgumentException("旧版 Balance.json 已停止支持。请参考新版 Balance.json 调整数值；原配置文件已保留。");
        }
    }
}
