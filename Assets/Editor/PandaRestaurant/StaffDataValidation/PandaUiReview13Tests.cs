#if UNITY_EDITOR
using NUnit.Framework;

public class PandaUiReview13Tests
{
    [TestCase("보상 없음", "")]
    [TestCase("다음 B까지 600점", "")]
    [TestCase("???", "")]
    [TestCase("보상 {0}개", "TOKEN")]
    [TestCase("NaN점", "VALUE")]
    [TestCase("아이템 갯수", "COPY")]
    [TestCase("5%%", "UNIT")]
    [TestCase("popup.grade.next", "KEY")]
    [TestCase("다음  보상", "SPACE")]
    [TestCase("문자\uFFFD", "GLYPH")]
    public void CheckCandidate(string text, string expected)
    {
        Assert.AreEqual(expected, PandaUiReview13.Flags(text));
    }
}
#endif
