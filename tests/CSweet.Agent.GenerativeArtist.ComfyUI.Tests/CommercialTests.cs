using System.Text.Json;
using CSweet.Agent.SDK;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.GenerativeArtist.ComfyUI.Tests;

public partial class MediaJourneyTests
{
    [Theory]
    [InlineData("still")]
    [InlineData("subtle")]
    [InlineData("balanced")]
    [InlineData("dynamic")]
    [InlineData("cut")]
    public async Task Commercial_approved_shot_or_ordered_cut_survives_restart(string mode)
    {
        bool cut=mode=="cut";
        var lastClip=Guid.NewGuid();
        CommercialPart[] parts=cut ?
            [new(asset,5,"clip",Caption:"A bright start"),new(reference,5,"clip"),new(lastClip,5,"clip",Caption:"Shop today")] :
            [new(reference,5,mode,mode=="still" ? "" : "Slow push in on the red teapot. Soft steam rises.")];
        var brief=new CommercialBrief(Guid.NewGuid(),Guid.NewGuid(),cut?null:Guid.NewGuid(),1280,720,parts);
        var input=Setup(brief.ToMessage(),attached:true,clips:cut?[lastClip,reference,asset]:null);
        var delivery=Guid.NewGuid();
        var result=await Host("image").DeliverEventAsync(CommunicationEvents.MessageReceived,input,delivery);
        Assert.True(result.Succeeded,result.Error);
        var job=Assert.Single(requests);
        Assert.Equal(message,job.Origin!.MessageId);
        Assert.Equal(MediaOperationTypeKeys.VideoEditV1,job.OperationTypeKey);
        Assert.Equal(parts.Select(p=>p.AssetId),job.Input.GetProperty("sourceAssetIds").EnumerateArray().Select(e=>e.GetGuid()));
        var plan=job.Input.GetProperty("production").Deserialize<MediaProduction>(Web)!;
        Assert.True(plan.LocalOnly);
        Assert.Equal(cut || mode=="still",plan.Local);
        Assert.Equal(cut?"join":"single",plan.Combine);
        var export=Assert.Single(plan.Exports);
        Assert.True(export.Mute);
        Assert.Equal(cut?15:5,export.Seconds);
        if (cut)
        {
            Assert.Equal(10,plan.Captions![1].Start);
            Assert.DoesNotContain("Shop today",job.Input.GetProperty("prompt").GetString());
        }
        await Host("image").DeliverEventAsync(CommunicationEvents.MessageReceived,input,delivery);
        Assert.Equal(job.IdempotencyKey,Assert.Single(requests).IdempotencyKey);
        if (Environment.GetEnvironmentVariable("KAI_COMMERCIAL_PROOF") is { Length:>0 } root)
            await File.WriteAllTextAsync(Path.Combine(root,mode+".json"),job.Input.GetRawText());
    }

    [Fact]
    public async Task Commercial_studio_approved_opening_uses_verified_product()
    {
        var wire=new CommercialBrief(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),1280,720,
            [new(reference,5,"subtle","Slow camera push towards the product.")]).ToMessage();
        if (Environment.GetEnvironmentVariable("KAI_COMMERCIAL_PROOF") is { Length:>0 } root &&
            File.Exists(Path.Combine(root,"studio.txt")))
            wire=await File.ReadAllTextAsync(Path.Combine(root,"studio.txt"));
        var photo=CommercialBrief.Parse(wire).Parts.Single().AssetId;
        var input=Setup(wire,attached:true,commercialPhoto:photo);
        await Host("image").DeliverEventAsync(CommunicationEvents.MessageReceived,input);
        var job=Assert.Single(requests);
        Assert.Equal(photo,job.Input.GetProperty("sourceAssetIds")[0].GetGuid());
        Assert.Equal(5,job.Input.GetProperty("durationSeconds").GetInt32());
        Assert.Equal(chat,job.Origin!.ConversationId);
    }

    [Fact]
    public async Task Commercial_captioned_cut_requires_supported_finishing()
    {
        var brief=new CommercialBrief(Guid.NewGuid(),Guid.NewGuid(),null,1280,720,
            [new(asset,5,"clip"),new(reference,5,"clip",Caption:"Shop now")]);
        var input=Setup(brief.ToMessage(),attached:true,clips:[reference,asset],captionInset:false);
        await Host("image").DeliverEventAsync(CommunicationEvents.MessageReceived,input);
        Assert.Empty(requests);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("wrong-source")]
    [InlineData("kind")]
    [InlineData("duration")]
    [InlineData("motion")]
    [InlineData("quote")]
    public async Task Commercial_invalid_or_unapproved_inputs_dispatch_no_media(string issue)
    {
        var part=new CommercialPart(issue=="wrong-source"?Guid.NewGuid():reference,issue=="duration"?11:5,
            issue=="motion"?"unsafe":"still");
        var brief=new CommercialBrief(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),720,1280,[part]);
        var text=(issue=="quote"?"Estimate only: ":"")+CommercialBrief.Prefix+JsonSerializer.Serialize(brief,Web);
        var input=Setup(text,attached:issue!="missing",video:issue=="kind");
        await Host("video").DeliverEventAsync(CommunicationEvents.MessageReceived,input);
        Assert.Empty(requests);
    }
}
