using System.Text.Json;
using AwesomeAssertions;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using Platform = GuildSaber.Common.StrongTypes.PlatformAccountId.Platform;

namespace GuildSaber.Common.UnitTests.StrongTypes;

public class PlatformAccountIdTests
{
    [Test]
    [Arguments("76561198126131670", Platform.Steam)]
    [Arguments("1122334455667788", Platform.MetaPC)]
    [Arguments("711", Platform.BeatLeaderNative)]
    [Arguments("9151344419390780414", Platform.ScoreSaberNative)]
    public void TryParse_ShouldExposeOnlyTheMatchingPlatform(string value, Platform platform)
    {
        PlatformAccountId.TryParse(value, out var id).Should().BeTrue();
        id.Kind.Should().Be(platform);
        (id.SteamId?.ToString()).Should().Be(platform == Platform.Steam ? value : null);
        (id.MetaPCId?.ToString()).Should().Be(platform == Platform.MetaPC ? value : null);
        (id.BeatLeaderNativeId?.ToString()).Should().Be(platform == Platform.BeatLeaderNative ? value : null);
        (id.ScoreSaberNativeId?.ToString()).Should().Be(platform == Platform.ScoreSaberNative ? value : null);

        BeatLeaderId.TryParse(value).IsSuccess.Should().Be(platform != Platform.ScoreSaberNative);
        ScoreSaberId.TryParse(value).IsSuccess.Should().Be(platform != Platform.BeatLeaderNative);
        ScoreSaberNativeId.TryParse(value).IsSuccess.Should().Be(platform == Platform.ScoreSaberNative);
        JsonSerializer.Deserialize<PlatformAccountId>(JsonSerializer.Serialize(id)).Should().Be(id);
    }

    [Test]
    public void Serialization_ShouldPreserveThePlatformIdInBothFormats()
    {
        const string value = "76561198126131670";
        const string quotedValue = $"\"{value}\"";
        var id = PlatformAccountId.TryParse(value).Value;
        var beatLeaderId = BeatLeaderId.TryParse(value).Value;

        JsonSerializer.Serialize(id).Should().Be(quotedValue);
        JsonSerializer.Serialize(beatLeaderId).Should().Be(quotedValue);
        JsonSerializer.Deserialize<PlatformAccountId>(value).Should().Be(id);
        JsonSerializer.Deserialize<PlatformAccountId>(quotedValue).Should().Be(id);
        JsonSerializer.Deserialize<BeatLeaderId>(value).Should().Be(beatLeaderId);
        JsonSerializer.Deserialize<BeatLeaderId>(quotedValue).Should().Be(beatLeaderId);
    }

    [Test]
    [Arguments(SteamId.MinValue, Platform.Steam)]
    [Arguments(SteamId.MaxValue, Platform.Steam)]
    [Arguments(MetaPCId.MinValue, Platform.MetaPC)]
    [Arguments(MetaPCId.MaxValue, Platform.MetaPC)]
    [Arguments(ScoreSaberNativeId.MinValue, Platform.ScoreSaberNative)]
    [Arguments(ScoreSaberNativeId.MaxValue, Platform.ScoreSaberNative)]
    public void ScoreSaberId_ShouldRoundTripItsPublicPlatform(ulong value, Platform platform)
    {
        var id = ScoreSaberId.TryCreate(value).Value;

        id.PlatformAccountId.Kind.Should().Be(platform);
        id.PlatformAccountId.Should().Be(PlatformAccountId.TryCreate(value).Value);
        BeatLeaderId.TryCreate(value).IsSuccess.Should().Be(platform != Platform.ScoreSaberNative);
        ((ulong)id).Should().Be(value);
        ScoreSaberId.TryParse(value.ToString()).Value.Should().Be(id);
        JsonSerializer.Serialize(id).Should().Be($"\"{value}\"");
        JsonSerializer.Deserialize<ScoreSaberId>(value.ToString()).Should().Be(id);
        JsonSerializer.Deserialize<ScoreSaberId>($"\"{value}\"").Should().Be(id);
    }

    [Test]
    public void ScoreSaberId_ShouldPreserveTheSuppliedAccount()
    {
        var steam = SteamId.TryCreate(76561198126131670).Value;
        var meta = MetaPCId.TryCreate(1122334455667788).Value;
        var native = ScoreSaberNativeId.TryCreate(9151344419390780414).Value;

        ((ScoreSaberId)steam).PlatformAccountId.SteamId.Should().Be(steam);
        ((ScoreSaberId)meta).PlatformAccountId.MetaPCId.Should().Be(meta);
        ((ScoreSaberId)native).PlatformAccountId.ScoreSaberNativeId.Should().Be(native);
        JsonSerializer.Serialize(native).Should().Be($"\"{native}\"");
        JsonSerializer.Deserialize<ScoreSaberNativeId>(native.ToString()).Should().Be(native);
        JsonSerializer.Deserialize<ScoreSaberNativeId>($"\"{native}\"").Should().Be(native);
    }

    [Test]
    [Arguments("09151344419390780414")]
    [Arguments("+9151344419390780414")]
    [Arguments("9151344419390780414 ")]
    [Arguments("0076561198126131670")]
    public void TryParse_ShouldRejectNonCanonicalScoreSaberIds(string value)
    {
        ScoreSaberNativeId.TryParse(value).IsFailure.Should().BeTrue();
        PlatformAccountId.TryParse(value).IsFailure.Should().BeTrue();
        ScoreSaberId.TryParse(value).IsFailure.Should().BeTrue();
    }

    [Test]
    public void ScoreSaberId_ShouldRejectNativeQuestIds()
    {
        BeatLeaderId.TryCreate(711).IsSuccess.Should().BeTrue();
        ScoreSaberId.TryCreate(711).IsFailure.Should().BeTrue();
        ScoreSaberId.TryParse("711").IsFailure.Should().BeTrue();
        Action readNumber = () => JsonSerializer.Deserialize<ScoreSaberId>("711");
        Action readString = () => JsonSerializer.Deserialize<ScoreSaberId>("\"711\"");

        readNumber.Should().Throw<JsonException>();
        readString.Should().Throw<JsonException>();
    }

    [Test]
    [Arguments(0UL)]
    [Arguments(BeatLeaderNativeId.MaxValue + 1)]
    [Arguments(MetaPCId.MinValue - 1)]
    [Arguments(SteamId.MaxValue + 1)]
    [Arguments(ScoreSaberNativeId.MinValue - 1)]
    [Arguments(ScoreSaberNativeId.MaxValue + 1)]
    [Arguments(ulong.MaxValue)]
    public void TryCreate_ShouldRejectValuesOutsideAllPlatforms(ulong value)
    {
        ScoreSaberNativeId.TryCreate(value).IsFailure.Should().BeTrue();
        PlatformAccountId.TryCreate(value).IsFailure.Should().BeTrue();
        BeatLeaderId.TryCreate(value).IsFailure.Should().BeTrue();
        ScoreSaberId.TryCreate(value).IsFailure.Should().BeTrue();
    }
}