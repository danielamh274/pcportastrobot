namespace AstroHybrid.App.Services.Trophies
{
    public static class TrophyArchive
    {
        public static byte[]? ReadEntry(string archivePath, string entryName)
        {
            using var archive = ZArchiveReader.Open(archivePath);
            if (!archive.Entries.TryGetValue(entryName, out var entry) || entry.IsDirectory ||
                entry.Size > (ulong)UcpReader.MaxPackageSize) return null;
            return archive.ReadEntry(entry, default);
        }
    }
}
