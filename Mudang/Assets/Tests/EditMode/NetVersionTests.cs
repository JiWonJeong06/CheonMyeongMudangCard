using Mudang.Core.Net;
using NUnit.Framework;

namespace Mudang.Tests
{
    public class NetVersionTests
    {
        [Test]
        public void 같은_버전이면_통과()
        {
            Assert.IsNull(NetVersion.Check(NetVersion.BuildPayload("0.1.0"), "0.1.0"));
        }

        [Test]
        public void 버전이_다르면_거절()
        {
            var reason = NetVersion.Check(NetVersion.BuildPayload("0.1.1"), "0.1.0");
            Assert.IsNotNull(reason);
            StringAssert.Contains("0.1.1", reason);
        }

        [Test]
        public void 다른_게임이나_빈_접속은_거절()
        {
            Assert.IsNotNull(NetVersion.Check("", "0.1.0"));
            Assert.IsNotNull(NetVersion.Check("cheonmyeong|0.1.0|1", "0.1.0"));
            Assert.IsNotNull(NetVersion.Check($"mudang|0.1.0|{NetVersion.Protocol + 1}", "0.1.0"));
        }
    }
}
