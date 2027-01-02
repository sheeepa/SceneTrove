using static SceneTrove.ApplicationContracts.StudioOutput;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;

namespace SceneTrove.UseCases;

public sealed partial class StudioExecutor
{
    static CameraPose Camera(StudioOptions o)
    {
        var c=o.Camera??new();
        if(c.Orbit is <-360 or >360 || c.Tilt is <-89 or >89 || c.Scale is <0.1f or >10 ||
           c.PanX is <-2 or >2 || c.PanY is <-2 or >2 || c.Slot is <-1 or >4095 ||
           !Enum.IsDefined(c.Mode) || !Enum.IsDefined(c.Light))throw Invalid();
        return c;
    }

    async Task<ReadReply> ViewAsync(StudioRequest w,CancellationToken ct)
    {
        var item=w.Items.Single();
        var o=w.Options;
        var key=w.Action.Key;
        if(key is "mesh_info" or "render_mesh")
        {
            await using var model=await (services.Viewer??throw Denied()).OpenAsync(item,ct);
            await model.ValidateAsync(ct);
            var info=model.Summary;
            if(key=="mesh_info")return Data(new {info.Format,info.Unit,info.Basis,info.Axes,info.Triangles,info.Positions,
                slots=info.Slots.Length,info.HasUv,info.Textures,info.HasCustomCover,info.GeneratedNormals});
            var pose=Camera(o);
            if(pose.Slot>=info.Slots.Length)throw Invalid();
            var frame=await model.RenderAsync(pose,320,320,ct);
            if(frame.Width!=320 || frame.Height!=320 || frame.Bgra.Length!=320*320)throw Denied();
            await model.ValidateAsync(ct);
            await w.Check(ct);
            return new(Png:services.Encode(frame));
        }
        using var texture=await (services.Textures??throw Denied()).OpenAsync(item,ct);
        await texture.ValidateAsync(ct);
        var t=texture.Info;
        if(key=="texture_info")return Data(new {t.Format,t.Width,t.Height,t.Depth,t.Alpha,t.DeclaredSpace,t.FloatingPoint});
        var settings=(o.Texture??new()) with {Edge=320};
        if(!Enum.IsDefined(settings.Space) || !Enum.IsDefined(settings.Channel) ||
            settings.Tiles is <1 or >8 || settings.Exposure is <-8 or >8)throw Invalid();
        var result=await texture.RenderAsync(settings,ct);
        await texture.ValidateAsync(ct);
        await w.Check(ct);
        if(key=="render_texture")return new(Png:result.Png);
        if(key!="sample_texture" || o.U is not (>=0 and <=1) || o.V is not (>=0 and <=1))throw Invalid();
        return Data(new {pixel=texture.Sample(result,o.U.Value,o.V.Value)});
    }
}
