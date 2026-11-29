using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using Mortal.Core;
using Mortal.Free;
using Mortal.Story;
using OBB.Framework.Extensions;
using UnityEngine;

namespace KnownUnknown
{
    internal enum CountUnit
    {
        Events,
        Lines,
        Both,
    }

    // 沒看過的內容有多少：事件 = 還有白字的入口(地點結果、任務、跳轉劇本),句 = 白字台詞
    internal struct Tally
    {
        public int Events;
        public int Lines;
        public int Ends;     // 汗青書(結局)
        public int Deaths;   // 生死簿

        public static CountUnit Unit = CountUnit.Both;

        public Tally(int events, int lines, int ends = 0, int deaths = 0)
        {
            Events = events;
            Lines = lines;
            Ends = ends;
            Deaths = deaths;
        }

        // 一堆沒看過的 key(台詞 + 講經堂項目)算成幾句、幾個結局、幾個死亡
        public static Tally Of(int events, ICollection<string> keys)
        {
            int ends = keys.Count(k => k.StartsWith(Library.End)), deaths = keys.Count(k => k.StartsWith(Library.Dead));
            return new Tally(events, keys.Count - ends - deaths, ends, deaths);
        }

        public static Tally operator +(Tally a, Tally b) =>
            new Tally(a.Events + b.Events, a.Lines + b.Lines, a.Ends + b.Ends, a.Deaths + b.Deaths);

        public bool Any => Lines + Ends + Deaths > 0;

        public override string ToString()
        {
            string s = Unit == CountUnit.Events ? $"{Events} 段"
                : Unit == CountUnit.Lines ? $"{Lines} 句"
                : $"{Events} 段・{Lines} 句";
            return s + (Ends > 0 ? $"・汗青書 {Ends}" : "") + (Deaths > 0 ? $"・生死簿 {Deaths}" : "");
        }
    }

    // 條件不足 / 現版本未開放用顏色分，不另外寫字(IMGUI rich text;日誌用 Plain 去掉)
    internal static class Paint
    {
        public const string Lacking = "#B48C5A";   // 條件不足：暗一點的土黃，不搶眼
        public const string Closed = "#8C8C8C";    // 現版本未開放：灰
        // 條件裡的每個比較：已達成 / 還沒。跟骰子大師同一組綠、紅
        public const string Met = "#A3B86C";
        public const string Unmet = "#CD594A";

        public static string Color(string color, string s) => $"<color={color}>{s}</color>";

        public static string Strip(string s) => Regex.Replace(s, "</?color[^>]*>", "");

        // 日誌用：拿掉顏色，灰色的標「(未開放)」,條件的綠 / 紅改標 ✓ / ✗
        public static string Plain(string s) =>
            (s.StartsWith($"<color={Closed}>") ? "(未開放)" : "")
            + Strip(s.Replace($"<color={Met}>", "✓").Replace($"<color={Unmet}>", "✗"));
    }

    // 一個入口的白字：現在走得到的，和被條件擋住的(原因 → 白字)
    internal class Outlook
    {
        public readonly HashSet<string> Open = new HashSet<string>();
        public readonly Dictionary<string, HashSet<string>> Locked = new Dictionary<string, HashSet<string>>();
        public readonly HashSet<string> Closed = new HashSet<string>();   // Locked 裡現版本拿不到的原因
        // 選項之後的擲骰、戰鬥結果定了才看得到的(「擲骰 >75」→ 白字):選單出現時還不知道會不會演到
        public readonly Dictionary<string, HashSet<string>> Later = new Dictionary<string, HashSet<string>>();

        public Tally Count => Tally.Of(Open.Count > 0 ? 1 : 0, Open);

        // 「1 段・3 句：小師妹好感 ≥ 20(目前 14)」;what 放最前面(「抽到「其他」」)。
        // 條件不足：整行土黃，裡面每個條件自己的綠 / 紅蓋過去；現版本未開放：整行灰，不分綠紅(反正拿不到)
        public IEnumerable<string> LockedLines(string what = "") =>
            Locked.Select(x => Closed.Contains(x.Key)
                ? Paint.Color(Paint.Closed, Paint.Strip($"{what}{Tally.Of(1, x.Value)}:{x.Key}"))
                : Paint.Color(Paint.Lacking, $"{what}{Tally.Of(1, x.Value)}:{x.Key}"));
    }

    internal class Hint
    {
        public string Where;   // 去哪裡、選哪個行動
        public string Chance;  // 這一趟看到白字的機率
        public string Detail;  // 沒看過的結果 / 登場人物
        public int Rank;       // 排序用：越大越前面
        public Tally Count;
        public List<string> Locked = new List<string>();   // 條件不足的白字(現版本未開放的要 ShowLocked)
        public bool Flag;      // 「本旬拿得到、之後解鎖白字」的旗標提示
        public List<Outcome> Outcomes = new List<Outcome>();   // 地點：各結果；旗標：取得處
    }

    // 選單上一個選項的提示
    internal class OptionHint
    {
        public string Text;                                // 「白字 1 段・2 句」「18% 抽到白字 …」「已看完」
        public List<string> Locked = new List<string>();
        public string Detail = "";                         // 日誌用：算進去的白字 key
    }

    // 地點事件表抽一次的結果
    internal struct Roll
    {
        public int Chance;              // 抽到還有白字的結果的機率(%)
        public Tally Count;             // 每個還有白字的結果算一段
        public List<string> Unseen;     // 「失敗 25%(唐中翎)」
        public List<string> Locked;     // 「抽到「其他」1 段・3 句:…」
        public List<Outcome> Outcomes;  // 還有白字(含未開放)的結果，F2 清單逐一列出、可以勾選指定
    }

    // 地點事件表的一個結果：勾選指定的單位
    internal class Outcome
    {
        public PositionResultData Table;
        public string Type;                  // 結果代碼(ResultType)
        public string Label;                 // 「抽到「其他」18%」或旗標的取得處
        public Tally Count;                  // 現在看得到的白字
        public List<string> Locked = new List<string>();
    }

    // 地圖上的一個入口：去哪個地點、在選單選哪一項，會抽到哪張事件表
    internal class Place
    {
        public string Where;              // 「去伙房 →「掌廚」」
        public FreePositionData Data;
        public string Action;             // 通往事件表的選單選項(劇本原文);沒有選單 = null
        public PositionResultData Table;
    }

    // 依當下遊戲狀態算提示。
    internal class Hints
    {
        private readonly StoryIndex _index;
        private readonly Cond _cond = new Cond();
        private readonly Dictionary<string, PositionResultData> _results = new Dictionary<string, PositionResultData>();
        private readonly HashSet<string> _systemFlags = new HashSet<string>(SystemFlags.Names);
        // 劇本 → 玩家看得懂的入口說明(「伙房「掌廚」抽到「其他」」),說旗標在哪裡拿用
        private Dictionary<string, string> _labels;

        // 也列出現版本拿不到的白字(條件永遠不會成立；劇透)
        public static bool ShowLocked;

        // PositionType 的 [StringValue];畫面上的名字在 Position/Name/<值>(enum 名「校場」畫面上是「練功場」)
        private static readonly string[] PlaceKeys =
        {
            "", "Mall", "Center", "Alchemy", "Forge", "BackMountain", "Room1", "Door", "Study", "Kitchen", "Room2", "Secret",
        };

        private static readonly Dictionary<string, HashSet<int>> NoFlags = new Dictionary<string, HashSet<int>>();

        public Hints(StoryIndex index)
        {
            _index = index;
            Capture();
        }

        // 地點事件表、Switch/Condition 表在劇情場景裡，只有跑劇情時才在記憶體。抓到就留著引用，回到地圖還能用。
        // 還沒進過劇情時用預載的複本(Preload)
        public bool HasResults => _results.Count > 0;

        public void Capture()
        {
            _cond.Capture();
            Preload.Merge(_results, p => p.name.ToLowerInvariant(), (a, b) => Preload.Mismatches(a, b, Rate), "地點事件表");
            Preload.SaveIfStale();
            _repeatable = null;
        }

        // 有自己入口的劇本(任務起點)。算「後續劇情」時走到這裡就停，免得主線一路串到結局。
        // 地點預設劇本不用列：沒有劇本會跳回去(離線工具確認過)。
        public static HashSet<string> StopSet() =>
            new HashSet<string>(Resources.FindObjectsOfTypeAll<MissionCheckData>().Select(m => m.StartScript.ToLowerInvariant()));

        // ---- 一個入口看得到 / 看不到的白字 ----

        // paths:入口走得到的每一項和沿途條件。同一段劇情裡自己會寫入的旗標(暫存旗標、前面選項設的)
        // 現在還沒設，但演到那裡時可能已經設了，所以只用到這些旗標的條件，拿寫入的值能成立就當成可能成立。
        // own:選單選項自己的分支條件。之後才有的擲骰、戰鬥結果另外放進 Later,不當成現在就擋住或成立
        // (戰鬥結果的旗標現在是上一場的)。null = 不分(地點、任務入口)
        private Outlook Look(IEnumerable<KeyValuePair<Item, Guard[]>> paths, HashSet<Guard> own = null)
        {
            List<KeyValuePair<Item, Guard[]>> all = paths.ToList();
            Dictionary<string, HashSet<int>> inStory = Written(all);
            Outlook o = new Outlook();
            Dictionary<Guard, string> memo = new Dictionary<Guard, string>();
            string Pending(Guard g)
            {
                if (own == null || own.Contains(g))
                    return null;
                if (!memo.TryGetValue(g, out string p))
                    memo[g] = p = PendingOf(g);
                return p;
            }
            // 走得到的路上要等的條件；有一條路不用等就算 Open
            Dictionary<string, List<string[]>> waits = new Dictionary<string, List<string[]>>();
            // 同一句可能有好幾條路走得到(兩個分支會合):有一條通就算看得到；都不通只列一個原因，條件不足的優先於未開放的
            Dictionary<string, string> placed = new Dictionary<string, string>();
            foreach (KeyValuePair<Item, Guard[]> x in all)
            {
                if (!StoryIndex.Seeable(x.Key.Kind) || Game.Seen(x.Key.Value) || o.Open.Contains(x.Key.Value))
                    continue;
                List<Guard> blockers = x.Value.Where(g => Pending(g) == null && Blocks(g, inStory)).Distinct().ToList();
                if (blockers.Count == 0)
                {
                    string[] wait = x.Value.Select(Pending).Where(p => p != null).Distinct().ToArray();
                    if (wait.Length == 0)
                        o.Open.Add(x.Key.Value);
                    else if (waits.TryGetValue(x.Key.Value, out List<string[]> ws))
                        ws.Add(wait);
                    else
                        waits[x.Key.Value] = new List<string[]> { wait };
                    continue;
                }
                // 現版本不可能成立的條件(旗標不會變成要的值、好感加不到)：沒勾就當它不存在
                bool closed = blockers.Any(g => _cond.Impossible(g, FlagValues, Gain));
                if (closed && !ShowLocked)
                    continue;
                List<string> needs = blockers.Select(g => _cond.Need(g, FlagSource)).Where(w => w != null).Distinct().ToList();
                string why = string.Join(";還要 ", Absorb(needs));
                if (placed.TryGetValue(x.Key.Value, out string before))
                {
                    if (closed || !o.Closed.Contains(before))
                        continue;
                    o.Locked[before].Remove(x.Key.Value);
                }
                placed[x.Key.Value] = why;
                if (!o.Locked.TryGetValue(why, out HashSet<string> keys))
                    o.Locked[why] = keys = new HashSet<string>();
                if (closed)
                    o.Closed.Add(why);
                keys.Add(x.Key.Value);
            }
            foreach (KeyValuePair<string, List<string[]>> w in waits.Where(w => !o.Open.Contains(w.Key)))
            {
                string why = StoryIndex.Pending(w.Value);
                if (!o.Later.TryGetValue(why, out HashSet<string> keys))
                    o.Later[why] = keys = new HashSet<string>();
                keys.Add(w.Key);
            }
            foreach (HashSet<string> keys in o.Locked.Values)
            {
                keys.ExceptWith(o.Open);
                keys.ExceptWith(waits.Keys);
            }
            foreach (string why in o.Locked.Where(x => x.Value.Count == 0).Select(x => x.Key).ToList())
                o.Locked.Remove(why);
            return o;
        }

        private Outlook Look(string script) => Look(_index.Paths(script));

        // 戰鬥結果的旗標：CombatLevel 打贏設 1(C00000 打輸設 0,C00001、C00004 打輸設 2)
        private static readonly Regex CombatFlag = new Regex("^C0000\\d$");

        // 選項之後才定的條件怎麼說：擲骰「擲骰 >75」;只看戰鬥結果旗標的 Switch「打贏」「打輸」。其他 = null
        private string PendingOf(Guard g)
        {
            if (g.Roll != null)
                return "擲骰 " + g.Roll;
            if (g.Kind != GuardKind.Switch)
                return null;
            List<FlagData> flags = _cond.Flags(g).ToList();
            if (flags.Count == 0 || !flags.All(f => CombatFlag.IsMatch(f.name)))
                return null;
            return _cond.HoldsIf(g, flags.ToDictionary(f => f, f => 1)) == true ? "打贏" : "打輸";
        }

        // A 且 (A 或 B) = A:另一個條件正好是某個「或」的其中一項，那個「或」不用列
        private static IEnumerable<string> Absorb(List<string> needs) =>
            needs.Where(n => !needs.Any(m => m != n && n.Split(new[] { " 或 " }, System.StringSplitOptions.None).Contains(m)));

        // 條件只用到這段劇情自己會寫的旗標：拿寫進去的值試，有一組成立才不算擋。
        // 只看「有寫」不看值會誤判：ch6_4_1 開頭 SetFlag("M60010", 0),後面 Switch 要 M60010 = 1,永遠不成立
        private bool Blocks(Guard g, Dictionary<string, HashSet<int>> inStory)
        {
            if (_cond.Holds(g) != false)
                return false;
            List<FlagData> flags = _cond.Flags(g).ToList();
            if (flags.Count == 0 || !flags.All(f => inStory.ContainsKey(f.name)))
                return true;
            if (flags.Any(f => inStory[f.name] == null))
                return false;
            return !_cond.CanHold(g, flags.ToDictionary(f => f, f => inStory[f.name]));
        }

        // 這段劇情會寫入的旗標 → 寫入的值；有 AddFlag 的值不固定，記 null(當成什麼值都可能)
        private static Dictionary<string, HashSet<int>> Written(IEnumerable<KeyValuePair<Item, Guard[]>> all)
        {
            Dictionary<string, HashSet<int>> w = new Dictionary<string, HashSet<int>>();
            foreach (Item i in all.Select(x => x.Key).Where(i => i.Kind == ItemKind.Flag))
            {
                if (w.TryGetValue(i.Value, out HashSet<int> vs) && vs == null)
                    continue;
                if (i.Add)
                    w[i.Value] = null;
                else if (vs == null)
                    w[i.Value] = new HashSet<int> { i.Number };
                else
                    vs.Add(i.Number);
            }
            return w;
        }

        // 旗標還可能被寫成哪些值：Lua 寫過的值；遊戲系統會寫入的不知道寫什麼，null = 什麼都可能
        private HashSet<int> FlagValues(FlagData f) => _systemFlags.Contains(f.name) ? null : _index.FlagValues(f.name);

        // Lua 以外會改好感的角色(新一輪繼承、商店、戰鬥)
        private static readonly HashSet<int> SystemRelationships = new HashSet<int>(SystemFlags.Relationships);

        // 好感最多加多少；null = 沒上限。地點事件的結果劇本可以一直抽，有一份會加好感就沒上限
        // (劉顎：女弟子房偷窺失敗每次 +1,第 5 章前都能刷)
        private int? Gain(RelationshipStat r)
        {
            string id = r.Type.GetStringValue();
            if (SystemRelationships.Contains((int)r.Type) || _index.GainWriters(id).Any(Repeatable().Contains))
                return null;
            return _index.Gain(id);
        }

        private HashSet<string> _repeatable;

        // 地點事件表抽得到的結果劇本
        private HashSet<string> Repeatable() =>
            _repeatable ?? (_repeatable = new HashSet<string>(_results.Values.SelectMany(pr => pr.List.Where(e => e != null).Select(e => ScriptOf(pr, e)))));

        // 旗標去哪裡拿：只列寫進去的值合 wants 的劇本(ch6_4_1 只會把 M60014 寫成 0,要 1 的不能指去那裡)
        private string FlagSource(FlagData f, System.Func<int, bool> wants)
        {
            // 現在的值就行了(「或」裡已經達成的那幾項),不用說去哪拿
            if (wants(f.State))
                return null;
            List<string> writers = _index.FlagWriters(f.name, wants).ToList();
            List<string> where = writers
                .Select(s => _labels != null && _labels.TryGetValue(s, out string l) ? l : null)
                .Where(l => l != null).Distinct().Take(2).ToList();
            if (where.Count > 0)
                return "取得：" + string.Join("、", where);
            if (_systemFlags.Contains(f.name))
                return "由戰鬥或遊戲系統設定";
            if (writers.Any())
                return "劇情中取得";
            // 要的是開新遊戲的初始值(小師妹不在唐門 = 0):這一輪改不回去，換一輪才有
            if (wants(Cond.Default(f)))
                return "新一輪的初始值";
            // 有劇情寫這個旗標，但寫的值都不合(攻略上官螢只會被設成 2,要 1 的拿不到);灰色判斷用範圍，不會把它判成不可能
            return _index.FlagWriters(f.name).Any() ? "劇情只會設成別的值" : null;
        }

        // ---- 地點事件表 ----

        // 完全照 PositionResultData.GetResult / PositionEvent:依清單順序取機率 > 0 的事件，
        // 同一個結果代碼只算第一筆，在 1..總和 之間均勻抽。
        public Roll RollOf(PositionResultData pr)
        {
            List<KeyValuePair<PositionEventData, int>> events = Events(pr);
            int sum = events.Sum(x => x.Value);
            Roll roll = new Roll { Unseen = new List<string>(), Locked = new List<string>(), Outcomes = new List<Outcome>() };
            int hit = 0;
            foreach (KeyValuePair<PositionEventData, int> x in events)
            {
                string script = ScriptOf(pr, x.Key);
                Outlook o = Look(script);
                roll.Locked.AddRange(o.LockedLines($"抽到「{Label(pr, x.Key)}」"));
                string cast0 = _index.Cast(script, 2);
                if (o.Open.Count > 0 || o.Locked.Count > 0)
                    roll.Outcomes.Add(new Outcome
                    {
                        Table = pr,
                        Type = x.Key.ResultType,
                        Label = $"抽到「{Label(pr, x.Key)}」{100 * x.Value / sum}%" + (cast0.Length > 0 ? $"({cast0})" : ""),
                        Count = o.Count,
                        Locked = o.LockedLines().ToList(),
                    });
                if (o.Open.Count == 0)
                    continue;
                hit += x.Value;
                roll.Count += o.Count;
                string cast = _index.Cast(script, 2);
                roll.Unseen.Add($"{Label(pr, x.Key)} {100 * x.Value / sum}%" + (cast.Length > 0 ? $"({cast})" : ""));
            }
            roll.Chance = sum == 0 ? 0 : 100 * hit / sum;
            roll.Locked = roll.Locked.Distinct().ToList();
            return roll;
        }

        // 這張事件表現在抽不抽得到這個結果代碼
        public bool CanRoll(PositionResultData pr, string type)
        {
            _cond.Forget();
            return Events(pr).Any(x => x.Key.ResultType == type);
        }

        private List<KeyValuePair<PositionEventData, int>> Events(PositionResultData pr)
        {
            HashSet<string> types = new HashSet<string>();
            List<KeyValuePair<PositionEventData, int>> events = new List<KeyValuePair<PositionEventData, int>>();
            foreach (PositionEventData e in pr.List)
            {
                if (e == null)
                    continue;
                int rate = Rate(e);
                if (rate > 0 && types.Add(e.ResultType))
                    events.Add(new KeyValuePair<PositionEventData, int>(e, rate));
            }
            return events;
        }

        // 同 PositionEventData.GetRate(),但不呼叫它:DiceMaster 在 GetRate 上掛 patch,
        // 碰到玩家指定的事件會回 99999 並清掉指定，插件一呼叫就把玩家的選擇吃掉
        private int Rate(PositionEventData e)
        {
            Traverse t = Traverse.Create(e);
            if (t.Field("_toggleCondition").GetValue<bool>() && !_cond.Eval(t.Field("_activeCondition").GetValue<ConditionResultItem>()))
                return 0;
            int rate = t.Field("_defaultRate").GetValue<int>();
            foreach (PositionEventRateItem r in t.Field("_eventRateItem").GetValue<PositionEventRateItem[]>())
            {
                if (_cond.Eval(r.Condition))
                    rate += r.Rate;
            }
            return Mathf.Max(rate, 0);
        }

        // ---- 選單 ----

        // 選單上某個選項：選了會看到多少白字。null = 這個選單不認得
        public OptionHint ForOption(string script, string option)
        {
            _cond.Forget();
            EnsureLabels();
            Item[] items = _index.OptionItems(script, option, outer => !outer.Any(g => Blocks(g, NoFlags)), out HashSet<Guard> own);
            if (items == null)
                return null;
            OptionHint hint = new OptionHint();
            List<string> parts = new List<string>();
            // 只看這個選項的分支：這個劇本裡直接出現的台詞算一段，每個跳轉出去的劇本各算一段
            List<KeyValuePair<Item, Guard[]>> inline = new List<KeyValuePair<Item, Guard[]>>();
            List<Outlook> looks = new List<Outlook>();
            foreach (Item i in items)
            {
                if (StoryIndex.Seeable(i.Kind) || i.Kind == ItemKind.Flag)
                    inline.Add(new KeyValuePair<Item, Guard[]>(i, i.Guards));
                else if (i.Kind == ItemKind.Script)
                    looks.Add(Look(_index.Follow(i, script), own));
                else if (_results.TryGetValue(i.Value, out PositionResultData pr) && !i.Guards.Any(g => Blocks(g, NoFlags)))
                {
                    Roll r = RollOf(pr);
                    if (r.Count.Any)
                        parts.Add($"{r.Chance}% 抽到白字 {r.Count}");
                    hint.Locked.AddRange(r.Locked);
                    hint.Detail += $"[{i.Value}: {string.Join("、", r.Unseen)}]";
                }
            }
            looks.Insert(0, Look(inline, own));
            Tally t = looks.Aggregate(new Tally(), (a, o) => a + o.Count);
            if (t.Any)
                parts.Add($"白字 {t}");
            // 後面擲骰、戰鬥結果定了才有的分開寫：不是選了就一定看得到
            HashSet<string> open = new HashSet<string>(looks.SelectMany(o => o.Open));
            foreach (IGrouping<string, string> later in looks.SelectMany(o => o.Later)
                .SelectMany(x => x.Value.Select(k => new KeyValuePair<string, string>(x.Key, k)))
                .Where(x => !open.Contains(x.Value)).GroupBy(x => x.Key, x => x.Value))
            {
                HashSet<string> keys = new HashSet<string>(later);
                parts.Add($"{later.Key}才有白字 {Tally.Of(1, keys)}");
                hint.Detail += $"[{later.Key}: {string.Join(",", keys)}]";
            }
            hint.Locked.AddRange(looks.SelectMany(o => o.LockedLines()));
            hint.Detail += string.Join(",", open);
            hint.Text = parts.Count == 0 ? "已看完" : string.Join(",", parts);
            return hint;
        }

        // ---- F2 清單 / 地圖提示：這一旬去哪裡能看到白字 ----

        public List<Hint> ForTurn()
        {
            _cond.Forget();
            EnsureLabels();
            List<Hint> hints = new List<Hint>();
            AddMissions(hints);
            AddPlaces(hints);
            if (HasResults)
                AddFlags(hints);
            hints.Sort((a, b) => b.Rank != a.Rank ? b.Rank.CompareTo(a.Rank) : b.Count.Lines.CompareTo(a.Count.Lines));
            return hints;
        }

        private static List<MissionCheckData> ActiveMissions()
        {
            MissionManagerData mm = MissionManagerData.Instance;
            List<MissionCheckData> active = new List<MissionCheckData>();
            if (mm.ActiveSubMissions != null)
                active.AddRange(mm.ActiveSubMissions.Values);
            if (mm.MainMissionStart && mm.MainCheckData != null)
                active.Add(mm.MainCheckData);
            return active;
        }

        private void AddMissions(List<Hint> hints)
        {
            foreach (MissionCheckData m in ActiveMissions())
            {
                string start = m.StartScript.ToLowerInvariant();
                Outlook o = Look(start);
                if (o.Open.Count == 0 && o.Locked.Count == 0)
                    continue;
                // 不用指定地點的任務，這一旬本來就會自己演，提示只是讓你知道
                bool auto = m.Position == PositionType.無;
                string cast = _index.Cast(start);
                hints.Add(new Hint
                {
                    Where = auto ? "(本旬自動發生)" : "去" + PlaceName(m.Position),
                    Chance = o.Open.Count == 0 || auto ? "" : "必定",
                    Detail = "劇情" + (cast.Length > 0 ? ",登場：" + cast : ""),
                    Rank = o.Open.Count == 0 ? -2 : auto ? -1 : 1000,
                    Count = o.Count,
                    Locked = o.LockedLines().ToList(),
                });
            }
        }

        private void AddPlaces(List<Hint> hints)
        {
            foreach (Place x in Places())
            {
                Roll roll = RollOf(x.Table);
                if (!roll.Count.Any && roll.Locked.Count == 0)
                    continue;
                hints.Add(new Hint
                {
                    Where = x.Where,
                    Chance = roll.Count.Any ? roll.Chance + "%" : "",
                    Detail = roll.Count.Any ? "沒看過的結果：" + string.Join("、", roll.Unseen) : "目前條件不足",
                    Rank = roll.Count.Any ? roll.Chance : -2,
                    Count = roll.Count,
                    Locked = roll.Locked,
                    Outcomes = roll.Outcomes,
                });
            }
        }

        // 本旬地圖上點得到的地點事件表：「去伙房 →「掌廚」」→ 事件表。地點資料跟著地圖場景，只在地圖上查得到。
        private IEnumerable<Place> Places()
        {
            foreach (FreePositionData place in Resources.FindObjectsOfTypeAll<FreePositionData>())
            {
                string start = DefaultScript(place);
                if (!_index.Has(start) || Disabled(place))
                    continue;
                string where = "去" + place.name.Split('_').Last();
                HashSet<string> seen = new HashSet<string>();
                foreach (Item i in _index.Walk(start, gs => !gs.Any(g => Blocks(g, NoFlags))))
                {
                    if (i.Kind != ItemKind.Position || !seen.Add(i.Value) || !_results.TryGetValue(i.Value, out PositionResultData pr))
                        continue;
                    string action = _index.ActionOf(i.Value);
                    yield return new Place
                    {
                        // 沒有選單選項 = 一進地點就抽(大門：抽到「特殊」直接演，其他結果才出現鬧市/外堡/行商選單)
                        Where = where + (action == null ? "(進去就抽，不用選)" : $" →「{Text.OptionLabel(action)}」"),
                        Data = place,
                        Action = action,
                        Table = pr,
                    };
                }
            }
        }

        // 事件表在地圖上的入口；本旬去不了 = null
        public Place PlaceOf(PositionResultData table) => Places().FirstOrDefault(p => p.Table == table);

        // ---- 本旬拿得到、之後會解鎖白字的旗標 ----

        // 被旗標條件擋住的白字(所有入口；靜態，第一次用時建)
        private class Gated
        {
            public string Key;
            public Guard[][] Ways;   // 走得到這一句的每條路；有一條沒被擋就看得到
            public string Root;
            public Dictionary<string, HashSet<int>> InStory;   // 這個入口自己會寫入的旗標和值
            public HashSet<string> Flags;     // 沿途條件牽涉到的旗標
        }

        private List<Gated> _gated;

        // 每條路都有條件擋著才算擋住
        private bool Blocked(Gated g) => g.Ways.All(w => w.Any(x => Blocks(x, g.InStory)));
        private Dictionary<string, FlagData> _flags;

        // 本旬可以去的入口：(說明, 劇本)。地點事件表每個機率 > 0 的結果、本旬的任務
        // 本旬可以去的入口：(說明與可指定的結果, 劇本)。地點事件表每個機率 > 0 的結果、本旬的任務
        private IEnumerable<KeyValuePair<Outcome, string>> TurnEntries()
        {
            foreach (Place t in Places())
            {
                List<KeyValuePair<PositionEventData, int>> events = Events(t.Table);
                int sum = events.Sum(x => x.Value);
                foreach (KeyValuePair<PositionEventData, int> e in events)
                    yield return new KeyValuePair<Outcome, string>(new Outcome
                    {
                        Table = t.Table,
                        Type = e.Key.ResultType,
                        Label = $"{t.Where}抽到「{Label(t.Table, e.Key)}」({100 * e.Value / sum}%)",
                    }, ScriptOf(t.Table, e.Key));
            }
            foreach (MissionCheckData m in ActiveMissions())
                yield return new KeyValuePair<Outcome, string>(new Outcome
                {
                    Label = m.Position == PositionType.無 ? "本旬的劇情" : $"去{PlaceName(m.Position)}的劇情",
                }, m.StartScript.ToLowerInvariant());
        }

        // 每條任務線目前在等的那一步(條件還沒成立的)。已過期的(指定的旬、區間已過)不算
        private List<KeyValuePair<string, MissionCheckData>> PendingMissions()
        {
            MissionManagerData mm = MissionManagerData.Instance;
            List<KeyValuePair<string, MissionCheckData>> pending = new List<KeyValuePair<string, MissionCheckData>>();
            List<MissionData> lines = new List<MissionData> { Traverse.Create(mm).Field("_main").GetValue<MissionData>() };
            lines.AddRange(Traverse.Create(mm).Field("_subMissions").GetValue<SubMissionsData>().List);
            HashSet<MissionCheckData> active = new HashSet<MissionCheckData>(ActiveMissions());
            foreach (MissionData line in lines.Where(l => l != null && l.CurrentKey != "clear"))
            {
                MissionCheckData m = Traverse.Create(line).Field("_missions").GetValue<MissionCheckData[]>()
                    .FirstOrDefault(x => x != null && x.Key == line.CurrentKey);
                if (m == null || active.Contains(m) || Expired(m))
                    continue;
                // 任務線多半沒有描述(名字是 S0030 這種代碼),改用登場人物
                string desc = Traverse.Create(line).Field("_desc").GetValue<string>();
                string cast = _index.Cast(m.StartScript.ToLowerInvariant(), 2);
                pending.Add(new KeyValuePair<string, MissionCheckData>(
                    !string.IsNullOrEmpty(desc) ? $"任務「{desc}」" : cast.Length > 0 ? $"{cast}的任務" : "一段任務", m));
            }
            return pending;
        }

        private static bool Expired(MissionCheckData m)
        {
            Traverse t = Traverse.Create(m);
            if (!t.Field("_active").GetValue<bool>())
                return true;
            if (!t.Field("_dayCheck").GetValue<bool>())
                return false;
            GameTime now = PlayerStatManagerData.Instance.GameTime;
            TimeCheckType type = t.Field("_timeCheckType").GetValue<TimeCheckType>();
            if (type == TimeCheckType.特定)
                return t.Field("_specificTime").GetValue<GameTime>() < now;
            if (type == TimeCheckType.區間)
                return t.Field("_maxTime").GetValue<GameTime>() < now;
            return false;
        }

        private bool MissionReady(MissionCheckData m) =>
            Traverse.Create(m).Field("_conditions").GetValue<ConditionResultItem[]>().All(_cond.Eval);

        private void BuildGated()
        {
            _flags = new Dictionary<string, FlagData>();
            foreach (FlagData f in Resources.FindObjectsOfTypeAll<FlagData>())
                _flags[f.name] = f;
            HashSet<string> roots = new HashSet<string>(Resources.FindObjectsOfTypeAll<MissionCheckData>()
                .Select(m => m.StartScript.ToLowerInvariant()));
            foreach (PositionResultData pr in _results.Values)
                roots.UnionWith(pr.List.Where(e => e != null).Select(e => ScriptOf(pr, e)));
            _gated = new List<Gated>();
            // 同一個分支條件出現在很多條路徑上；每次重查會一直碰 Unity 物件(== null、name),很慢
            Dictionary<Guard, string[]> names = new Dictionary<Guard, string[]>();
            string[] Names(Guard g)
            {
                if (!names.TryGetValue(g, out string[] n))
                    names[g] = n = _cond.Flags(g).Select(f => f.name).ToArray();
                return n;
            }
            foreach (string root in roots.Where(_index.Has))
            {
                List<KeyValuePair<Item, Guard[]>> all = _index.Paths(root).ToList();
                Dictionary<string, HashSet<int>> inStory = Written(all);
                foreach (IGrouping<string, Guard[]> ways in all.Where(x => StoryIndex.Seeable(x.Key.Kind)).GroupBy(x => x.Key.Value, x => x.Value))
                {
                    HashSet<string> flags = new HashSet<string>(ways.SelectMany(w => w).SelectMany(Names));
                    if (flags.Count > 0)
                        _gated.Add(new Gated { Key = ways.Key, Ways = ways.ToArray(), Root = root, InStory = inStory, Flags = flags });
                }
            }
        }

        // 暫存旗標(同一段劇情裡設、讀，用完就清)不算
        private static bool Temporary(FlagData f) => (f.DevNote ?? "").Contains("暫存");

        private void AddFlags(List<Hint> hints)
        {
            if (_gated == null)
                BuildGated();
            // 本旬走得到的分支裡會寫入、而且會改變值的旗標 → 在哪裡拿
            Dictionary<FlagData, Dictionary<int, List<Outcome>>> writes = new Dictionary<FlagData, Dictionary<int, List<Outcome>>>();
            foreach (KeyValuePair<Outcome, string> e in TurnEntries())
            {
                List<KeyValuePair<Item, Guard[]>> all = _index.Paths(e.Value).ToList();
                Dictionary<string, HashSet<int>> inStory = Written(all);
                foreach (KeyValuePair<Item, Guard[]> x in all.Where(x => x.Key.Kind == ItemKind.Flag))
                {
                    if (!_flags.TryGetValue(x.Key.Value, out FlagData f) || Temporary(f) || x.Value.Any(g => Blocks(g, inStory)))
                        continue;
                    int v = x.Key.Add ? f.State + x.Key.Number : x.Key.Number;
                    if (v == f.State)
                        continue;
                    if (!writes.TryGetValue(f, out Dictionary<int, List<Outcome>> byValue))
                        writes[f] = byValue = new Dictionary<int, List<Outcome>>();
                    if (!byValue.TryGetValue(v, out List<Outcome> where))
                        byValue[v] = where = new List<Outcome>();
                    if (!where.Any(o => o.Label == e.Key.Label))
                        where.Add(e.Key);
                }
            }

            // 現在被擋住、跟這些旗標有關的白字
            List<Gated> blocked = _gated.Where(g => g.Flags.Overlaps(writes.Keys.Select(f => f.name))
                && !Game.Seen(g.Key) && Blocked(g)).ToList();
            List<KeyValuePair<string, MissionCheckData>> pending = PendingMissions().Where(m => !MissionReady(m.Value)).ToList();

            foreach (KeyValuePair<FlagData, Dictionary<int, List<Outcome>>> w in writes)
            {
                foreach (KeyValuePair<int, List<Outcome>> byValue in w.Value)
                {
                    // 假設拿到這個旗標，重新判斷；只算光靠它就解鎖的
                    Dictionary<string, HashSet<string>> unlocked = new Dictionary<string, HashSet<string>>();
                    List<string> what = new List<string>();
                    _cond.Assume(new Dictionary<FlagData, int> { { w.Key, byValue.Key } });
                    try
                    {
                        foreach (Gated g in blocked.Where(g => g.Flags.Contains(w.Key.name) && !Blocked(g)))
                        {
                            if (!unlocked.TryGetValue(g.Root, out HashSet<string> keys))
                                unlocked[g.Root] = keys = new HashSet<string>();
                            keys.Add(g.Key);
                        }
                        foreach (KeyValuePair<string, MissionCheckData> m in pending.Where(m => MissionReady(m.Value)))
                        {
                            string start = m.Value.StartScript.ToLowerInvariant();
                            HashSet<string> keys = new HashSet<string>(_index.Keys(start, _ => true).Where(k => !Game.Seen(k)));
                            if (keys.Count == 0)
                                continue;
                            unlocked[start] = keys;
                            what.Add(m.Key);
                        }
                        what.AddRange(unlocked.Keys.Where(r => !pending.Any(m => m.Value.StartScript.ToLowerInvariant() == r))
                            .Select(r => _labels != null && _labels.TryGetValue(r, out string l) ? l
                                : _index.Cast(r, 2).Length > 0 ? _index.Cast(r, 2) + "的劇情" : "其他劇情"));
                    }
                    finally
                    {
                        _cond.Assume(null);   // 中途出錯也要收掉假設，不然之後的判斷全帶著它
                    }
                    if (unlocked.Count == 0)
                        continue;
                    Tally count = unlocked.Values.Aggregate(new Tally(), (a, k) => a + Tally.Of(1, k));
                    hints.Add(new Hint
                    {
                        // 同一個旗標拿到不同值各一列，要寫出是哪個值，不然看起來一樣
                        Where = $"拿{Cond.FlagName(w.Key)} = {Cond.FlagValue(w.Key, byValue.Key)}",
                        Chance = "",
                        Detail = $"在：{string.Join("、", byValue.Value.Take(2).Select(o => o.Label))};之後解鎖：{string.Join("、", what.Distinct().Take(3))}",
                        Outcomes = byValue.Value.Where(o => o.Table != null).ToList(),
                        Rank = -3,
                        Count = count,
                        Flag = true,
                    });
                }
            }
        }

        // 要有地點事件表(劇情場景)和地點資料(地圖場景，跑劇情時也還在)才建得出來
        private void EnsureLabels()
        {
            if (_labels == null && HasResults && Resources.FindObjectsOfTypeAll<FreePositionData>().Length > 0)
                _labels = Labels();
        }

        // 劇本 → 入口說明。地點(含所有事件結果)和任務的劇本，連同跳轉下去的劇本都標上入口。
        // 不看條件：只是用來說「這個旗標在哪裡拿」。
        private Dictionary<string, string> Labels()
        {
            Dictionary<string, string> labels = new Dictionary<string, string>();
            void Mark(string script, string label)
            {
                if (!labels.ContainsKey(script))
                    labels[script] = label;
                foreach (KeyValuePair<Item, Guard[]> x in _index.Paths(script))
                {
                    if (x.Key.Kind == ItemKind.Script && !labels.ContainsKey(x.Key.Value))
                        labels[x.Key.Value] = label;
                }
            }
            foreach (FreePositionData place in Resources.FindObjectsOfTypeAll<FreePositionData>())
            {
                string start = DefaultScript(place);
                string name = place.name.Split('_').Last();
                foreach (Item i in _index.Walk(start, _ => true).Where(i => i.Kind == ItemKind.Position))
                {
                    if (!_results.TryGetValue(i.Value, out PositionResultData pr))
                        continue;
                    string action = _index.ActionOf(i.Value);
                    string where = name + (action == null ? "" : $"「{Text.OptionLabel(action)}」");
                    foreach (PositionEventData e in pr.List.Where(e => e != null))
                        Mark(ScriptOf(pr, e), $"{where}抽到「{Label(pr, e)}」");
                }
                Mark(start, name);
            }
            foreach (MissionCheckData m in Resources.FindObjectsOfTypeAll<MissionCheckData>())
            {
                string desc = Traverse.Create(m).Field("_desc").GetValue<string>();
                string start = m.StartScript.ToLowerInvariant();
                string cast = _index.Cast(start, 2);
                Mark(start, !string.IsNullOrEmpty(desc) ? $"劇情「{desc}」" : cast.Length > 0 ? $"{cast}的劇情" : "劇情");
            }
            return labels;
        }

        private static string PlaceName(PositionType p)
        {
            int i = (int)p;
            return i > 0 && i < PlaceKeys.Length ? Text.Get("Position/Name/" + PlaceKeys[i], p.ToString()) : p.ToString();
        }

        // 同 FreePositionData.GetActiveConditionResult() 的反面，但不呼叫會讓計數 +1 的 ConditionResultData.Execute()
        private bool Disabled(FreePositionData p)
        {
            object cond = Traverse.Create(p).Field("_disableCondition").GetValue();
            if (cond == null)
                return false;
            List<ConditionResultItem> items = Traverse.Create(cond).Field("_items").GetValue<List<ConditionResultItem>>();
            return items != null && items.Any(_cond.Eval);
        }

        public static string DefaultScript(FreePositionData p) =>
            (Traverse.Create(p).Field("_defaultScript").GetValue<string>() ?? "").ToLowerInvariant();

        // 劇本名是執行時拼的：_scriptPrefix + "_" + 結果代碼
        private static string ScriptOf(PositionResultData p, PositionEventData e) =>
            (Traverse.Create(p).Field("_scriptPrefix").GetValue<string>() + "_" + e.ResultType).ToLowerInvariant();

        // 結果的中文名:StoryMappingItem.Key 是「大失敗_001」這種，去掉尾碼；
        // 同一張表有兩個「正常」(正常_001、正常_002)就留著尾碼，不然看起來像同一個結果列了兩次
        private static string Label(PositionResultData pr, PositionEventData e)
        {
            string key = Key(e);
            return pr.List.Count(x => x != null && Stem(Key(x)) == Stem(key)) > 1 ? key : Stem(key);
        }

        private static string Key(PositionEventData e) =>
            Traverse.Create(e).Field("_config").Field("Key").GetValue<string>() ?? e.name;

        private static string Stem(string key)
        {
            int i = key.LastIndexOf('_');
            return i > 0 ? key.Substring(0, i) : key;
        }
    }
}
