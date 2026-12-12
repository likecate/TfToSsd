using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TfToSsd.Domain.Files;
using TfToSsd.Infrastructure.Copying;

namespace TfToSsd.Infrastructure.Tests;

/// <summary>清单哈希规范化契约测试。</summary>
public sealed class ManifestCodecTests
{
    [Fact]
    public void ComputeHash_ForFixedPayload_IsStable()
    {
        var payload = new ManifestPayload(
            1,
            "run-fixed",
            "Safe",
            "Complete",
            new[]
            {
                new ManifestFile(
                    "a.txt",
                    5,
                    new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero),
                    "sha256:aa",
                    "sha256:bb",
                    FileState.Verified,
                    null,
                    null)
            });

        var hash = ManifestCodec.ComputeHash(payload);

        Assert.Equal(
            "sha256:06abd7b115a62088e982c03c8e9ce48481d5be40cb534b3f7ab1e8cf51c9201b",
            hash);
    }
}
