using UnrealBuildTool;

public class SceneTroveBridge : ModuleRules
{
    public SceneTroveBridge(ReadOnlyTargetRules target) : base(target)
    {
        PCHUsage = PCHUsageMode.UseExplicitOrSharedPCHs;
        PrivateDependencyModuleNames.AddRange(new[] {
            "Core", "CoreUObject", "Engine", "UnrealEd", "ContentBrowser",
            "AssetRegistry", "AssetTools", "DesktopPlatform", "Json", "Slate", "SlateCore"
        });
    }
}
