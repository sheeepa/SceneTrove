using UnrealBuildTool;

public class ShijingBridge : ModuleRules
{
    public ShijingBridge(ReadOnlyTargetRules target) : base(target)
    {
        PCHUsage = PCHUsageMode.UseExplicitOrSharedPCHs;
        PrivateDependencyModuleNames.AddRange(new[] {
            "Core", "CoreUObject", "Engine", "UnrealEd", "ContentBrowser",
            "AssetRegistry", "AssetTools", "DesktopPlatform", "Json", "Slate", "SlateCore"
        });
    }
}
