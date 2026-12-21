namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private readonly Dictionary<string,GpuMesh?> robotHudMeshes = new(StringComparer.Ordinal);
    private GpuMesh? robotHud;

    internal void SetRobotHud(string assets,string key)
    {
        if (!robotHudMeshes.TryGetValue(key,out robotHud))
        {
            var payload=RobotHud.Load(assets,key);
            robotHud=payload.Length==0 ? null : Upload(payload);
            robotHudMeshes.Add(key,robotHud);
        }
    }

    private void DestroyRobotHud()
    {
        foreach(var hud in robotHudMeshes.Values)Destroy(hud);
        robotHudMeshes.Clear();
        robotHud=null;
    }
}
