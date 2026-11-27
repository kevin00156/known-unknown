using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Fungus;
using HarmonyLib;
using Mortal.Core;
using Mortal.Free;
using Mortal.Story;

namespace KnownUnknown
{
    // 插件用名字綁的遊戲內部成員。遊戲改版把它們改名時編譯照樣過，所以啟動時(Plugin.Hook)和發版前的測試
    // (tests/BindingsTests.cs,對著安裝的遊戲 DLL 跑)都用這裡對一次。新增用名字讀的欄位要加進來
    internal static class Bindings
    {
        // Traverse 讀的欄位。Traverse 找不到欄位不會報錯、只會回預設值，所以要先對
        private static readonly KeyValuePair<Type, string>[] Traversed =
        {
            Want<PositionEventData>("_toggleCondition"), Want<PositionEventData>("_activeCondition"),
            Want<PositionEventData>("_defaultRate"), Want<PositionEventData>("_eventRateItem"), Want<PositionEventData>("_config"),
            Want<PositionResultData>("_scriptPrefix"),
            Want<MissionManagerData>("_main"), Want<MissionManagerData>("_subMissions"),
            Want<MissionData>("_missions"), Want<MissionData>("_desc"),
            Want<MissionCheckData>("_active"), Want<MissionCheckData>("_dayCheck"), Want<MissionCheckData>("_timeCheckType"),
            Want<MissionCheckData>("_specificTime"), Want<MissionCheckData>("_maxTime"),
            Want<MissionCheckData>("_conditions"), Want<MissionCheckData>("_desc"),
            Want<FreePositionData>("_disableCondition"), Want<FreePositionData>("_defaultScript"),
            Want<ReadStorySystem>("_dicStoryIndex"),
            Want<MenuDialog>("nextOptionIndex"),
            Want<PositionController>("_positionData"),
        };

        private static KeyValuePair<Type, string> Want<T>(string field) => new KeyValuePair<Type, string>(typeof(T), field);

        // 對不上就丟 MissingMemberException / TypeInitializationException(Plugin.Mismatch 認得，會整個停用)
        public static void Check()
        {
            foreach (KeyValuePair<Type, string> w in Traversed)
            {
                if (AccessTools.Field(w.Key, w.Value) == null)   // 跟 Traverse 同一種找法(含父類別)
                    throw new MissingFieldException(w.Key.Name, w.Value);
            }
            // 往下一層讀的：_disableCondition 的 _items、_config 的 Key
            Nested<FreePositionData>("_disableCondition", "_items");
            Nested<PositionEventData>("_config", "Key");
            // 靜態欄位存取器在這裡一次接好，接不上就在這裡丟，不要等到算提示時每一幀丟
            RuntimeHelpers.RunClassConstructor(typeof(Cond).TypeHandle);
            RuntimeHelpers.RunClassConstructor(typeof(Dice).TypeHandle);
            AddOption();
        }

        private static void Nested<T>(string outer, string inner)
        {
            Type t = AccessTools.Field(typeof(T), outer).FieldType;
            if (AccessTools.Field(t, inner) == null)
                throw new MissingFieldException(t.Name, inner);
        }

        // Lua 的 choose() 每個選項呼叫一次的那個 AddOption 多載(4 個參數，第 3 個是 LuaEnvironment)
        public static MethodInfo AddOption() =>
            typeof(MenuDialog).GetMethods().FirstOrDefault(m =>
                m.Name == "AddOption" && m.GetParameters().Length == 4
                && m.GetParameters()[2].ParameterType.Name == "LuaEnvironment")
            ?? throw new MissingMethodException(nameof(MenuDialog), "AddOption");
    }
}
