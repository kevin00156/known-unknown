using Xunit;

namespace KnownUnknown.Tests
{
    // 旗標的值照遊戲備註寫出意思：同一個旗標拿到不同值時，清單上才分得出是哪一個
    public class FlagValueTests
    {
        [Theory]
        [InlineData("支持肩甲狀態 \n0:未知\n1:支持\n2: 反對", 2, "2:反對")]
        [InlineData("支持肩甲狀態 \n0:未知\n1:支持\n2: 反對", 1, "1:支持")]
        [InlineData("官兵大戰丐幫的結果\r\n1:官兵優勢\r\n2:丐幫優勢\r\n3.別派人馬", 2, "2:丐幫優勢")]
        [InlineData("官兵大戰丐幫的結果\r\n1:官兵優勢\r\n2:丐幫優勢\r\n3.別派人馬", 3, "3:別派人馬")]
        [InlineData("支持肩甲狀態 \n0:未知\n1:支持\n2: 反對", 5, "5")]   // 沒寫的值
        [InlineData("1:第一行是名字，不算", 1, "1")]
        [InlineData(null, 1, "1")]
        public void ShowsMeaningFromNote(string note, int value, string expected) =>
            Assert.Equal(expected, Cond.FlagValue(note, value));
    }
}
