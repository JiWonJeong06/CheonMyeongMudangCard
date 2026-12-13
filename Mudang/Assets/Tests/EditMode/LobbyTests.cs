using Mudang.Core.Net;
using NUnit.Framework;

namespace Mudang.Tests
{
    /// <summary>대기실 · 캐릭터 선택 규칙.</summary>
    public class LobbyTests
    {
        static readonly string[] Chars = { "a", "b", "c", "d" };

        [Test]
        public void 혼자면_세_자리_모두_맡고_시작()
        {
            var s = new LobbyState(Chars);
            for (int i = 0; i < 3; i++) Assert.IsNull(s.Take(0, i));
            Assert.IsNotNull(s.CanStart());
            Assert.IsNull(s.Pick(0, 0, "a"));
            Assert.IsNull(s.Pick(0, 1, "b"));
            Assert.IsNotNull(s.Pick(0, 2, "zzz"), "없는 캐릭터");
            Assert.IsNull(s.Pick(0, 2, "c"));
            Assert.IsNull(s.CanStart());
            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, s.PartyInSlotOrder());
        }

        [Test]
        public void 두명이면_각자_한_자리_이상()
        {
            var s = new LobbyState(Chars);
            s.AddPlayer(1);
            Assert.AreEqual(2, s.MaxSlotsPerPlayer);
            Assert.IsNull(s.Take(0, 0));
            Assert.IsNull(s.Take(0, 1));
            Assert.IsNotNull(s.Take(0, 2), "방장이 세 자리 다");
            Assert.IsNotNull(s.Take(1, 0), "남의 자리");
            Assert.IsNotNull(s.Pick(1, 0, "a"), "남의 자리에 캐릭터");
            Assert.IsNull(s.Take(1, 2));
            s.Pick(0, 0, "a"); s.Pick(0, 1, "b"); s.Pick(1, 2, "c");
            Assert.IsNull(s.CanStart());
        }

        [Test]
        public void 나간_사람_자리는_비움()
        {
            var s = new LobbyState(Chars);
            s.AddPlayer(1); s.AddPlayer(2);
            Assert.AreEqual(1, s.MaxSlotsPerPlayer);
            s.Take(0, 0); s.Take(1, 1); s.Take(2, 2);
            s.Pick(2, 2, "d");
            s.RemovePlayer(2);
            Assert.AreEqual(LobbyState.NoPlayer, s.Owner[2]);
            Assert.IsNull(s.Character[2]);
            Assert.IsNotNull(s.Take(2, 2), "나간 사람");
        }

        [Test]
        public void 주고받기_글과_이상한_글_거절()
        {
            var s = new LobbyState(Chars);
            s.AddPlayer(1);
            s.Take(0, 0); s.Take(1, 2); s.Pick(1, 2, "b");
            var copy = new LobbyState(Chars);
            Assert.IsTrue(copy.TryDecode(s.Encode()));
            Assert.AreEqual(s.Encode(), copy.Encode());
            Assert.IsFalse(copy.TryDecode("0;0,0;a,a;"));
            Assert.IsFalse(copy.TryDecode("0;0,5,-1;a,-,-;"), "방에 없는 주인");
            Assert.IsFalse(copy.TryDecode("0;0,-1,-1;hack,-,-;"), "없는 캐릭터");
            Assert.AreEqual(s.Encode(), copy.Encode(), "실패하면 그대로");
        }

        [Test]
        public void 저장한_판은_캐릭터_고정()
        {
            var s = new LobbyState(Chars);
            s.AddPlayer(1);
            Assert.IsNull(s.Lock(new[] { "c", "a", "b" }));
            s.Take(0, 0); s.Take(1, 1); s.Take(0, 2);
            Assert.IsNotNull(s.Pick(0, 0, "d"), "고정된 캐릭터 바꾸기");
            s.RemovePlayer(1);
            Assert.AreEqual("a", s.Character[1], "나가도 캐릭터는 그대로");
            var copy = new LobbyState(Chars);
            Assert.IsTrue(copy.TryDecode(s.Encode()));
            Assert.IsTrue(copy.Locked);
        }

        [Test]
        public void 닉네임_다듬기()
        {
            Assert.AreEqual("정지원", LobbyState.CleanName("  정지원 "));
            Assert.AreEqual("abc", LobbyState.CleanName("a;b,c|=<>"), "주고받기 기호 · 글자 꾸밈 빼기");
            Assert.AreEqual("가나다라마바사아자차", LobbyState.CleanName("가나다라마바사아자차카타"), "10자까지");
            Assert.IsNull(LobbyState.CleanName("   "));
            Assert.IsNull(LobbyState.CleanName(null));
        }

        [Test]
        public void 닉네임_주고받기()
        {
            var s = new LobbyState(Chars);
            s.AddPlayer(1);
            s.SetName(0, "무당");
            s.SetName(1, "<b>손님</b>");
            s.SetName(7, "없는 사람");
            var copy = new LobbyState(Chars);
            Assert.IsTrue(copy.TryDecode(s.Encode()));
            Assert.AreEqual("무당", copy.NameOf(0));
            Assert.AreEqual("b손님/b", copy.NameOf(1));
            Assert.IsNull(copy.NameOf(7));
            Assert.IsTrue(copy.TryDecode("0;0,-1,-1;a,-,-;"), "닉네임 칸 없는 예전 글");
            Assert.IsNull(copy.NameOf(0));
            Assert.IsFalse(copy.TryDecode("0;0,-1,-1;a,-,-;;5=누구"), "방에 없는 사람 닉네임");
            s.RemovePlayer(1);
            Assert.IsNull(s.NameOf(1), "나가면 닉네임도 지움");
        }

        [Test]
        public void 이미_있는_캐릭터는_옮기거나_서로_바꿈()
        {
            var s = new LobbyState(Chars);
            for (int i = 0; i < 3; i++) s.Take(0, i);
            s.Pick(0, 0, "a"); s.Pick(0, 2, "c");
            Assert.IsNull(s.Pick(0, 1, "c"), "빈 자리로 옮김");
            CollectionAssert.AreEqual(new[] { "a", "c", null }, s.PartyInSlotOrder());
            Assert.IsNull(s.Pick(0, 1, "a"), "있던 캐릭터와 서로 바꿈");
            CollectionAssert.AreEqual(new[] { "c", "a", null }, s.PartyInSlotOrder());

            var m = new LobbyState(Chars);
            m.AddPlayer(1);
            m.Take(0, 0); m.Take(1, 1); m.Pick(1, 1, "b");
            Assert.IsNotNull(m.Pick(0, 0, "b"), "다른 사람 자리 캐릭터는 못 가져옴");
            Assert.AreEqual("b", m.Character[1]);
        }
    }
}
