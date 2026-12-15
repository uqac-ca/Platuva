namespace Platuva.Content
{
    // Names and switches of the packed game content (YooAsset v3 underneath, with our own on-disk format).
    // The build side (Platuva > Content) and the runtime side both read these, change them in one place only.
    public static class ContentConfig
    {
        // The YooAsset package that holds the scenes and the UI art. Also the name of its folder on disk
        public const string PackageName = "core";

        // Folder under StreamingAssets: replaces YooAsset's default "yoo" (also used for its caches)
        public const string RootFolder = "content";

        // Prefix of the manifest files (<prefix>_core.version, <prefix>_core_<version>.bytes / .hash)
        public const string FilePrefix = "pv";

        // Hardening of the bundles before encryption. DisableTypeTree drops the type info ripping tools need;
        // such bundles only load in a player (the editor can't), so the menu builds keep type trees and only the
        // player build strips them. StripUnityVersion is ignored unless DisableTypeTree is off (Unity otherwise
        // writes empty bundles). Run Platuva > Content > Rebuild from scratch after changing these.
        public const bool StripUnityVersion = false;
        public const bool DisableTypeTree = true;
        public const bool ReplacePathsWithAddresses = true;
    }
}
