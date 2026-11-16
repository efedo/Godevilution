using System.Text.Json.Nodes;
using Devilution.Diablo;
using Devilution.Server.Stores;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeObjectAnimationProtocolTests
{
    [Fact]
    public void LiveObjectCursorNeverWidensTheCohortSchemaOrChangesSavedBytes()
    {
        var source = NativeMissileCohortFixture.Create(7);
        var value = new DiabloObjectState(100, 1, 7, 56, 56, false, 0, AuthoritativeObjectEffectKind.None, 0) {
            NativeObjectId = 9, AnimationFrame = 3,
        };
        var baseline = source with { Objects = [value] };
        var live = baseline with { Objects = [value with { NativeAnimation = new(3, 0, 2, 4) }] };
        var codec = new DiabloCohortCodec(); var bytes = codec.Serialize(baseline);
        Assert.Equal(bytes, codec.Serialize(live)); Assert.DoesNotContain("NativeAnimation", bytes);
        var restored = codec.Deserialize(bytes); Assert.Null(restored.Objects[0].NativeAnimation);
        Assert.Equal(value, restored.Objects[0]);
        var json = JsonNode.Parse(bytes)!.AsObject();
        json["Objects"]![0]!["NativeAnimation"] = new JsonObject();
        Assert.Throws<InvalidDataException>(() => codec.Deserialize(json.ToJsonString()));
    }
}
