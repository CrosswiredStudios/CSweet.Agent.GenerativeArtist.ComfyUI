using CSweet.Agent.SDK;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.GenerativeArtist.ComfyUI;

public sealed record CommercialRequest(Guid WorkstreamId,CommercialBrief Commercial);

public sealed partial class GenerativeArtistAgent
{
    private Task<AgentWorkResult> CommercialAsync(AgentCapabilityRequest work,CommercialRequest? request,
        AgentRuntimeContext context,CancellationToken ct,MediaJobOrigin? origin=null,string? key=null)
    {
        if (request?.Commercial is not { } brief)
            return Task.FromResult(AgentWorkResult.Failure("Choose a commercial shot or cut."));
        brief.Validate();
        var shot=brief.ShotId.HasValue;
        var first=brief.Parts[0];
        var animate=shot && first.Motion!="still";
        var captions=new List<MediaCaption>();
        var seconds=0;
        foreach(var part in brief.Parts)
        {
            if (!string.IsNullOrWhiteSpace(part.Caption))
                captions.Add(new(seconds,seconds+part.Seconds,part.Caption));
            seconds+=part.Seconds;
        }
        var font=captions.Count==0 ? 36 : Math.Min(48,brief.Width*84/(100*captions.Max(c=>c.Text.Length)));
        var export=new MediaExport(brief.Width,brief.Height,"contain","mp4",seconds,Fps:24,Mute:true,FontSize:font)
            { CaptionBottomInset=captions.Count==0 ? null : brief.Height/9 };
        var plan=new MediaProduction([export],Local:!animate,LocalOnly:true,Combine:shot?"single":"join",
            Captions:captions.Count==0 ? null : captions);
        var (w,h)=brief.Width==brief.Height ? (768,768) : brief.Width>brief.Height ? (1024,576) : (576,1024);
        var prompt=animate ? "Animate the supplied product photograph. Keep the product, packaging, lettering and proportions stable. No added text. "+first.Direction :
            shot ? "Hold the supplied photograph unchanged for the shot." : "Join the selected clips in order with hard cuts and timed copy.";
        return CreateAsync(work,new(request.WorkstreamId,"Commercial video","video",
            Width:animate?w:null,Height:animate?h:null,DurationSeconds:animate?seconds:null,
            SourceAssetIds:brief.Parts.Select(x=>x.AssetId).ToArray(),Production:plan,Motion:animate?first.Motion:null),
            context,ct,origin,key,new(prompt,null));
    }
}
