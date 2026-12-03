using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// UnityEngine.JsonUtility is native. This fixture handles its SaveState payload only.
// Inventory graph encoding, tag serialization callbacks and the outer ES3 file are game code.
public static class InventoryJsonFixture
{
    private static readonly Dictionary<PixelWindow, List<GraphNodeStorage>> windows = new Dictionary<PixelWindow, List<GraphNodeStorage>>();
    public static Func<GameItem> Factory(string id, int slots, Func<string,int,GameItem> make)
    {
        return () => make(id, slots);
    }
    public static Func<GameItem> Certifier, Centrifuge;
    // Pixel rows from the packaged PNG, in top-down order. Unity samples from the bottom.
    public static int CoverWidth;
    public static byte[] CoverAlpha;
    public static UnityEngine.Sprite VanillaManual;
    public static UnityEngine.Sprite LoadCoverAtlas(string atlas, string key)
    {
        return atlas == "Items/items_misc" && key == "manual1" ? VanillaManual : null;
    }
    public static UnityEngine.Rect CoverRect(UnityEngine.Sprite sprite)
    {
        return new UnityEngine.Rect(0, 0, CoverWidth, CoverAlpha.Length / CoverWidth);
    }
    public static UnityEngine.Color CoverPixel(UnityEngine.Sprite sprite, int x, int y)
    {
        int row = CoverAlpha.Length / CoverWidth - 1 - y;
        return new UnityEngine.Color(0, 0, 0, CoverAlpha[row * CoverWidth + x] / 255f);
    }
    public static bool CertifierSurface(ref GameItem __result) { __result=Certifier(); return false; }
    public static bool CentrifugeSurface(ref GameItem __result) { __result=Centrifuge(); return false; }
    public static void SetSlots(PixelWindow window, List<GraphNodeStorage> slots) { windows[window] = slots; }
    public static List<GraphNodeStorage> Slots(PixelWindow window)
    {
        List<GraphNodeStorage> result;
        if (windows.TryGetValue(window, out result)) return result;
        var storage = window.childElement as GraphNodeStorage;
        return storage == null ? new List<GraphNodeStorage>() : new List<GraphNodeStorage> { storage };
    }
    private static readonly BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static IEnumerable<FieldInfo> Stored(Type type)
    {
        if (type != typeof(SaveState) && type != typeof(SaveItemNode) && type != typeof(GridShapeBuilder) && type != typeof(TagState))
            throw new InvalidOperationException("Unexpected Unity save object: " + type);
        return type.GetFields(Fields).Where(f => (f.IsPublic || f.IsDefined(typeof(UnityEngine.SerializeField), false)) &&
            f.Name != "itemState" && f.Name != "tempLink");
    }

    private static JToken Encode(object value)
    {
        if (value == null) return JValue.CreateNull();
        var type = value.GetType();
        if (type.IsPrimitive || type.IsEnum || value is string) return JToken.FromObject(value);
        var seq = value as IEnumerable;
        if (seq != null) return new JArray(seq.Cast<object>().Select(Encode));
        var result = new JObject();
        var node = value as SaveItemNode;
        if (node != null) node.OnBeforeSerialize();
        foreach (var field in Stored(type)) result[field.Name] = Encode(field.GetValue(value));
        return result;
    }

    private static object Decode(JToken value, Type type)
    {
        if (value.Type == JTokenType.Null) return null;
        if (type.IsPrimitive || type.IsEnum || type == typeof(string)) return value.ToObject(type);
        var array = value as JArray;
        if (array != null) {
            Type element = type.IsArray ? type.GetElementType() : type.GetGenericArguments()[0];
            if (type.IsArray) {
                Array result = Array.CreateInstance(element, array.Count);
                for (int i = 0; i < result.Length; i++) result.SetValue(Decode(array[i], element), i);
                return result;
            }
            var list = (IList)Activator.CreateInstance(type);
            foreach (var item in array) list.Add(Decode(item, element));
            return list;
        }
        var target = type == typeof(TagState) ? System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type) : Activator.CreateInstance(type);
        foreach (var field in Stored(type)) {
            JToken fieldValue;
            if (((JObject)value).TryGetValue(field.Name, out fieldValue)) field.SetValue(target, Decode(fieldValue, field.FieldType));
        }
        var node = target as SaveItemNode;
        if (node != null) node.OnAfterDeserialize();
        return target;
    }

    public static string ToJson(object state) { return Encode((SaveState)state).ToString(Formatting.None); }
    public sealed class Physical {
        public string Root, Id, Shape, Tags, Composition, Credentials;
        public int Parent, Slot, Count;
        public bool Owned, ObsoleteTag;
    }
    // Use each inventory's local uuid only to find its persistent parent UID.
    public static Dictionary<int,Physical> Snapshot(PlayerStore store)
    {
        var result = new Dictionary<int,Physical>();
        foreach(var field in typeof(PlayerStore).GetFields(Fields).Where(f => f.Name.EndsWith("InvJSON"))) {
            var raw = field.GetValue(store) as string;
            if(String.IsNullOrEmpty(raw)) continue;
            var nodes=FromJson(raw).saveItems;
            var byId=nodes.ToDictionary(n=>n.uuid);
            foreach(var parent in nodes)
            for(int i=0;i<parent.childItems.Count;i++) {
                var n=byId[parent.childItems[i]];
                if(n.uniqueId<=0) continue;
                // Duplicated physical IDs cannot be used to witness an individual transfer.
                if(result.ContainsKey(n.uniqueId)) throw new InvalidOperationException("Duplicate historical UID "+n.uniqueId);
                var selected=n.itemState.dict.Where(k=> k.Key.StartsWith("PE_CERTIFIER_") || k.Key=="MODULE_UPGRADE_STAGE_INT" ||
                    k.Key=="PE_REGISTRATION_CHARGES" || k.Key=="PE_REGISTRATION_PROGRESS" || k.Key.StartsWith("CURRENT_PART_"))
                    .Where(k=>k.Key!="PE_CERTIFIER_LAYOUT_V3")
                    .Select(k=>k.Key+"="+Encode(k.Value).ToString(Formatting.None)).OrderBy(v=>v);
                var parts=n.itemState.dict.Where(k=>k.Key.StartsWith("CURRENT_PART_") && k.Value.GetInt()!=0)
                    .Select(k=>k.Key+"="+k.Value.GetInt()).OrderBy(v=>v);
                var credentials=new [] {"PE_PHARMA_ORIGIN_V2","PE_PHARMA_BRAND_STAMP","PE_PHARMA_ISOTOPE_V2","PE_PHARMA_NETWORK_V2","PE_PHARMA_EXTRACTED_V2"}
                    .Where(k=>n.itemState.IsTag(k)).Select(k=>k+"="+n.itemState.dict[k].GetString());
                result.Add(n.uniqueId,new Physical { Root=field.Name, Id=n.identifier, Count=n.unitCount,
                    Parent=Object.ReferenceEquals(parent,nodes[0]) ? 0 : parent.uniqueId, Slot=parent.childItemInventoryNode[i],
                    Shape=Encode(n.itemModifiedShape).ToString(Formatting.None), Owned=n.itemState.IsTag("IS_OWNED_TAG"), Tags=String.Join("|",selected),
                    Composition=String.Join("|",parts), Credentials=String.Join("|",credentials), ObsoleteTag=n.itemState.dict.ContainsKey("PE_PHARMA_CERTIFIED") ||
                    n.itemState.dict.ContainsKey("PE_PHARMA_UNCERTIFIED") || n.itemState.dict.ContainsKey("PE_PHARMA_BASE_NAME") });
            }
        }
        return result;
    }
    public static SaveState FromJson(string text)
    {
        return (SaveState)Decode(JObject.Parse(text), typeof(SaveState));
    }
}
