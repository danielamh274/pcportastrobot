using System.IO;
using System.Linq;
using AstroHybrid.App.Services;
using Xunit;

namespace AstroHybrid.App.Tests
{
    public sealed class PackageSourceTests
    {
        [Theory]
        [InlineData("game.PKG")]
        [InlineData("  \"G:\\Games\\EP9000-PPSA21567_00-0000000000000000-A0118-V0118.pkg\"  ")]
        [InlineData("PPSA21567.ffpfsc")]
        [InlineData("PPSA21567.FFPFS")]
        [InlineData("PPSA21567.ffpkg")]
        [InlineData("D:\\backup\\PPSA21567.exfat")]
        public void PackagesAndImagesAreStandaloneArchives(string path)
        {
            Assert.True(GameSource.IsArchive(path));
            Assert.True(GameSource.IsImage(path));
        }

        [Fact]
        public void ZArchivesAndFoldersAreNotImages()
        {
            Assert.False(GameSource.IsImage("game.zar"));
            Assert.False(GameSource.IsImage("dump"));
            Assert.False(GameSource.IsImage("game.ffpfsc.txt"));
        }

        [Fact]
        public void ImagesWithParamJsonInSceSysNeedNoMetadataCopy()
        {
            var listing = new PackageReader.Listing { Kind = "exFAT in a PFS container" };
            foreach (var (path, dir, size) in new[] {
                ("eboot.bin", false, 300000L), ("sce_module", true, 0L), ("sce_module/libc.prx", false, 50000L),
                ("sce_sys", true, 0L), ("sce_sys/param.json", false, 146L), ("data", true, 0L) })
                listing.Entries[path] = new PackageReader.Entry(path, dir, size);
            Assert.Equal(new[] { "eboot.bin", "sce_sys", "sce_module/libc.prx" }, GameSource.PackageSetupPaths(listing).ToArray());
        }

        private static PackageReader.Listing Listing(params (string Path, bool Dir, long Size)[] entries)
        {
            var listing = new PackageReader.Listing { Kind = "PS5 PKG (debug/fake)", ContentId = "EP9000-PPSA21567_00-0000000000000000" };
            foreach (var e in entries) listing.Entries[e.Path] = new PackageReader.Entry(e.Path, e.Dir, e.Size);
            return listing;
        }

        private static PackageReader.Listing Complete() => Listing(
            ("pkg_metadata", true, 0), ("pkg_metadata/param.json", false, 3058),
            ("eboot.bin", false, 259312827), ("param.sfx", false, 1191), ("args.txt", false, 110),
            ("sce_module", true, 0), ("sce_module/libc.prx", false, 10), ("sce_module/libc.guest.prx", false, 10),
            ("sce_module/libSceNpCppWebApi.prx", false, 10),
            ("sce_sys", true, 0), ("sce_sys/keystone", false, 96), ("data", true, 0), ("data/a.bin", false, 5));

        [Fact]
        public void SetupPathsTakeStartupFilesAndMetadataParamJson()
        {
            var paths = GameSource.PackageSetupPaths(Complete());
            Assert.Equal(new[] { "eboot.bin", "sce_sys", "sce_module/libc.prx", "sce_module/libSceNpCppWebApi.prx", "args.txt", "param.sfx",
                GameSource.PackageParamJson }, paths.ToArray());
        }

        [Fact]
        public void SetupPathsPreferTheInnerParamJson()
        {
            var listing = Complete();
            listing.Entries["sce_sys/param.json"] = new PackageReader.Entry("sce_sys/param.json", false, 3058);
            Assert.DoesNotContain(GameSource.PackageParamJson, GameSource.PackageSetupPaths(listing));
        }

        [Fact]
        public void PackagesWithoutReadableGameFilesAreRefusedWithTheReason()
        {
            var listing = Listing(("pkg_metadata/param.json", false, 3058));
            listing.Notes.Add("inner image (NAPS) could not be opened: test");
            var error = Assert.Throws<InvalidDataException>(() => GameSource.PackageSetupPaths(listing));
            Assert.Contains("inner image (NAPS) could not be opened", error.Message);
        }

        [Theory]
        [InlineData("sce_module")]
        [InlineData("sce_sys")]
        [InlineData("data")]
        public void PackagesMissingARequiredDirectoryAreRefused(string missing)
        {
            var listing = Complete();
            foreach (var key in listing.Entries.Keys.Where(k => k == missing || k.StartsWith(missing + "/")).ToList()) listing.Entries.Remove(key);
            var error = Assert.Throws<InvalidDataException>(() => GameSource.PackageSetupPaths(listing));
            Assert.Contains(missing, error.Message);
        }

        [Fact]
        public void PackagesWithOnlyGuestModulesAreRefused()
        {
            var listing = Complete();
            listing.Entries.Remove("sce_module/libc.prx");
            listing.Entries.Remove("sce_module/libSceNpCppWebApi.prx");
            Assert.Throws<InvalidDataException>(() => GameSource.PackageSetupPaths(listing));
        }

        [Fact]
        public void TheRecordedPackageIsReadBack()
        {
            var root = Path.Combine(Path.GetTempPath(), "astrohybrid-pkg-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                Assert.Null(GameSetup.ReadApp0Image(root));
                File.WriteAllText(Path.Combine(root, GameSetup.App0ImageFile), "  G:\\Games\\astro.pkg\r\n");
                Assert.Equal("G:\\Games\\astro.pkg", GameSetup.ReadApp0Image(root));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
