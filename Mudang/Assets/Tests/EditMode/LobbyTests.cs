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
            Assert.IsNotNull(s.Pick(0, 2, "a"), "같은 캐릭터 둘");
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
    }
}
