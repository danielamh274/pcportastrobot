using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AstroHybrid.App.Models;
using AstroHybrid.App.Services;
using Xunit;

namespace AstroHybrid.App.Tests
{
    public sealed class ControllerPromptsTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(),
            "astrohybrid-prompts-" + Guid.NewGuid().ToString("N"));

        public ControllerPromptsTests()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            try { Directory.Delete(_root, true); }
            catch { }
        }

        private static ControllerPrompts.PromptAsset Asset(string name, byte[] payload, params (int Block, byte Value)[] patches)
        {
            var hash = SHA256.Create().ComputeHash(payload);
            var list = patches.Select(p =>
            {
                var data = Enumerable.Repeat(p.Value, 16).ToArray();
                return new ControllerPrompts.PromptPatch(p.Block, data);
            }).ToArray();
            return new ControllerPrompts.PromptAsset(name, hash, list);
        }

        private static byte[] Payload(byte value = 0)
        {
            var payload = new byte[0x10000];
            if (value != 0) for (var i = 0; i < payload.Length; i++) payload[i] = value;
            return payload;
        }

        private void WriteOriginal(string relative, byte[] payload, byte headerValue = 0x5A)
        {
            var path = Path.Combine(_root, "Build", "RunHybrid", "app0",
                relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var bytes = new byte[0x10000 + payload.Length];
            for (var i = 0; i < 0x10000; i++) bytes[i] = headerValue;
            Buffer.BlockCopy(payload, 0, bytes, 0x10000, payload.Length);
            File.WriteAllBytes(path, bytes);
        }

        private string ModPath(string relative) => Path.Combine(_root, "mods", relative.Replace('/', Path.DirectorySeparatorChar));

        [Fact]
        public void DefaultIsPlayStationAndInvalidValuesFallBack()
        {
            var settings = new AppSettings();
            Assert.Equal(0, settings.ControllerPrompts);

            settings.ControllerPrompts = 7;
            settings.Sanitize();
            Assert.Equal(0, settings.ControllerPrompts);

            settings.ControllerPrompts = -1;
            settings.Sanitize();
            Assert.Equal(0, settings.ControllerPrompts);

            settings.ControllerPrompts = 1;
            settings.Sanitize();
            Assert.Equal(1, settings.ControllerPrompts);
        }

        [Fact]
        public void PromptChoiceSurvivesTheSettingsFileAndStaysIndependent()
        {
            var settings = new AppSettings { Controller = 2, ControllerPrompts = 1 };
            var manager = new SettingsManager(_root);
            manager.Save(settings);

            var json = File.ReadAllText(manager.GetSettingsPath());
            Assert.Contains("\"prompts\": 1", json);

            var loaded = new SettingsManager(_root).Load();
            Assert.Equal(1, loaded.ControllerPrompts);
            Assert.Equal(2, loaded.Controller);

            loaded.Sanitize();
            Assert.Equal(1, loaded.ControllerPrompts);
            Assert.Equal(2, loaded.Controller);
        }

        [Fact]
        public void MissingPromptValueLoadsAsPlayStation()
        {
            var directory = Path.Combine(_root, "Build");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "astrohybrid-settings.json"),
                JsonSerializer.Serialize(new { pad = 2, fps = 0 }));

            var loaded = new SettingsManager(_root).Load();
            Assert.Equal(0, loaded.ControllerPrompts);
            Assert.Equal(2, loaded.Controller);
        }

        [Fact]
        public void DeswizzleAndSwizzleRoundTrip()
        {
            var payload = new byte[0x10000];
            new Random(4).NextBytes(payload);
            var linear = ControllerPrompts.Deswizzle(payload);
            Assert.Equal(payload, ControllerPrompts.Swizzle(linear));
        }

        [Fact]
        public void XboxWritesOnlyThePatchedBlocks()
        {
            var name = "data/prein/ui/gfx/test-prompts.gnfp";
            var payload = Payload();
            WriteOriginal(name, payload);
            var asset = Asset(name, payload, (5, 0x11), (1000, 0x22));

            var result = ControllerPrompts.Sync(_root, ControllerPrompts.Xbox, null, new[] { asset },
                new[] { Path.Combine(_root, "dump") }, null);

            Assert.Equal(1, result.Applied);
            var originalPath = Path.Combine(_root, "Build", "RunHybrid", "app0", "data", "prein", "ui", "gfx", "test-prompts.gnfp");
            Assert.Equal(0x10000 + 0x10000, new FileInfo(originalPath).Length);
            Assert.All(File.ReadAllBytes(originalPath).Skip(0x10000), b => Assert.Equal(0x00, b));
            var written = File.ReadAllBytes(ModPath(name));
            Assert.Equal(0x10000 + 0x10000, written.Length);
            Assert.All(written.Take(0x10000), b => Assert.Equal(0x5A, b));

            var linear = ControllerPrompts.Deswizzle(written.Skip(0x10000).ToArray());
            for (var block = 0; block < 64 * 64; block++)
            {
                var expected = block == 5 ? 0x11 : block == 1000 ? 0x22 : 0x00;
                for (var i = 0; i < 16; i++)
                    Assert.Equal(expected, linear[block * 16 + i]);
            }

            var manifest = Path.Combine(_root, "mods", ".astrohybrid-controller-prompts.json");
            Assert.True(File.Exists(manifest));
        }

        [Fact]
        public void PlayStationRemovesGeneratedFilesAndKeepsUserMods()
        {
            var name = "data/prein/ui/gfx/test-prompts.gnfp";
            var payload = Payload();
            WriteOriginal(name, payload);
            var asset = Asset(name, payload, (5, 0x11));
            ControllerPrompts.Sync(_root, ControllerPrompts.Xbox, null, new[] { asset }, null, null);
            Assert.True(File.Exists(ModPath(name)));

            var userMod = ModPath("data/prein/ui/gfx/user-made.gnfp");
            Directory.CreateDirectory(Path.GetDirectoryName(userMod)!);
            File.WriteAllBytes(userMod, new byte[] { 1, 2, 3 });

            var result = ControllerPrompts.Sync(_root, ControllerPrompts.PlayStation, null, new[] { asset }, null, null);

            Assert.Equal(1, result.Removed);
            Assert.False(File.Exists(ModPath(name)));
            Assert.True(File.Exists(userMod));
            Assert.False(File.Exists(Path.Combine(_root, "mods", ".astrohybrid-controller-prompts.json")));
        }

        [Fact]
        public void PlayStationPrunesTheDirectoriesItCreated()
        {
            var name = "data/prein/ui/gfx/test-prompts.gnfp";
            var payload = Payload();
            WriteOriginal(name, payload);
            var asset = Asset(name, payload, (5, 0x11));
            ControllerPrompts.Sync(_root, ControllerPrompts.Xbox, null, new[] { asset }, null, null);
            ControllerPrompts.Sync(_root, ControllerPrompts.PlayStation, null, new[] { asset }, null, null);

            Assert.False(Directory.Exists(Path.Combine(_root, "mods", "data")));
            Assert.False(Directory.Exists(Path.Combine(_root, "mods")));
        }

        [Fact]
        public void FingerprintMismatchWritesNothing()
        {
            var name = "data/prein/ui/gfx/test-prompts.gnfp";
            WriteOriginal(name, Payload(0x01));
            var asset = Asset(name, Payload(0x02), (5, 0x11));

            var result = ControllerPrompts.Sync(_root, ControllerPrompts.Xbox, null, new[] { asset }, null, null);

            Assert.Equal(0, result.Applied);
            Assert.Equal(1, result.Skipped);
            Assert.False(File.Exists(ModPath(name)));
        }

        [Fact]
        public void ExistingUserFileIsNeverOverwritten()
        {
            var name = "data/prein/ui/gfx/test-prompts.gnfp";
            var payload = Payload();
            WriteOriginal(name, payload);
            var destination = ModPath(name);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            var userBytes = new byte[] { 9, 9, 9 };
            File.WriteAllBytes(destination, userBytes);
            var asset = Asset(name, payload, (5, 0x11));

            var result = ControllerPrompts.Sync(_root, ControllerPrompts.Xbox, null, new[] { asset }, null, null);

            Assert.Equal(0, result.Applied);
            Assert.Equal(1, result.Skipped);
            Assert.Equal(userBytes, File.ReadAllBytes(destination));
        }

        [Fact]
        public void ModsFolderInsideTheGameDumpIsRefused()
        {
            var name = "data/prein/ui/gfx/test-prompts.gnfp";
            var payload = Payload();
            WriteOriginal(name, payload);
            var asset = Asset(name, payload, (5, 0x11));

            var result = ControllerPrompts.Sync(_root, ControllerPrompts.Xbox, null, new[] { asset },
                new[] { _root }, null);

            Assert.Equal(0, result.Applied);
            Assert.False(File.Exists(ModPath(name)));
        }

        [Fact]
        public void ArchiveReaderSuppliesTheOriginalTexture()
        {
            var name = "data/prein/ui/gfx/test-prompts.gnfp";
            var payload = Payload();
            var original = new byte[0x10000 + payload.Length];
            for (var i = 0; i < 0x10000; i++) original[i] = 0x33;
            Buffer.BlockCopy(payload, 0, original, 0x10000, payload.Length);

            var archivePath = ZArchiveFixture.Create(Path.Combine(_root, "archive"),
                new Dictionary<string, byte[]> { { name, original } });
            var asset = Asset(name, payload, (7, 0x44));
            using var archive = ZArchiveReader.Open(archivePath);
            byte[]? Reader(string guest) => archive.Entries.TryGetValue(guest, out var entry)
                ? archive.ReadEntry(entry, System.Threading.CancellationToken.None) : null;

            var result = ControllerPrompts.Sync(_root, ControllerPrompts.Xbox, Reader, new[] { asset }, null, null);

            Assert.Equal(1, result.Applied);
            var written = File.ReadAllBytes(ModPath(name));
            Assert.All(written.Take(0x10000), b => Assert.Equal(0x33, b));
            Assert.Equal(0x44, ControllerPrompts.Deswizzle(written.Skip(0x10000).ToArray())[7 * 16]);
        }

        [Fact]
        public void ShippedAssetsMatchTheVerifiedLayout()
        {
            Assert.Equal(25, ControllerPrompts.Assets.Count);
            foreach (var asset in ControllerPrompts.Assets)
            {
                Assert.StartsWith("data/prein/ui/gfx/", asset.Name);
                Assert.EndsWith(".gnfp", asset.Name);
                Assert.Equal(32, asset.PayloadHash.Length);
                Assert.NotEmpty(asset.Patches);
                Assert.Equal(asset.Patches.Count, asset.Patches.Select(p => p.Block).Distinct().Count());
                Assert.All(asset.Patches, patch =>
                {
                    Assert.InRange(patch.Block, 0, 64 * 64 - 1);
                    Assert.Equal(16, patch.Data.Length);
                });
            }
        }

        [Fact]
        public void ShippedBundleCoversBothVerifiedBuildsAndAll31Languages()
        {
            var bundle = ControllerPrompts.Bundle;
            Assert.Equal(25, bundle.Textures.Count);
            Assert.Equal(2, bundle.Texts.Count);
            var hashes = bundle.Texts.Select(t => BitConverter.ToString(t.FileHash).Replace("-", "").ToLowerInvariant()).ToArray();
            Assert.Equal(2, hashes.Distinct().Count());
            Assert.Contains("17b449ac5dbaea71938c8220a2961b020a7c5f3dc519de598be544cf6937e44e", hashes); // PPSA21564 01.007.000
            Assert.Contains("ad57929126284e8f6e7dcc0d1d9773886caab8119d139cdff6692f6f0f833ee3", hashes); // PPSA21567 01.019.000

            foreach (var textAsset in bundle.Texts)
            {
                Assert.Equal("data/common/game_text.xml", textAsset.Name);
                Assert.Equal(32, textAsset.FileHash.Length);
                Assert.Equal(31, textAsset.Rules.Select(r => r.Language).Distinct().Count());
                Assert.DoesNotContain(textAsset.Rules, r => r.Find.Contains("\n") || r.Find.Contains("\r"));
                Assert.Contains(textAsset.Rules, r => r.Language == "us" && r.Tag == "options_acc_camera_exp_01" && r.Replace.Contains("B"));
                Assert.Contains(textAsset.Rules, r => r.Language == "ja" && r.Tag == "options_acc_camera_exp_01" && r.Find == "\u3007" && r.Replace == "B");
                Assert.Contains(textAsset.Rules, r => r.Language == "hu" && r.Tag == "options_acc_camera_exp_01" && r.Find == "az O gomb" && r.Replace == "a B gomb");
                Assert.Contains(textAsset.Rules, r => r.Language == "tr" && r.Tag == "options_acc_camera_exp_01" && r.Find == "O " && r.Replace == "B ");
                Assert.Contains(textAsset.Rules, r => r.Language == "us" && r.Tag == "options_acc_doublepush_exp_02" && r.Find == "L2" && r.Replace == "LT");
                Assert.Contains(textAsset.Rules, r => r.Language == "us" && r.Tag == "options_acc_hold_exp_02" && r.Find == "R2" && r.Replace == "RT");
            }
        }

        [Fact]
        public void ShippedTextRulesApplyCleanlyToAll31LanguagesWithCrLfAndLf()
        {
            foreach (var textAsset in ControllerPrompts.Bundle.Texts)
            {
                foreach (var nl in new[] { "\r\n", "\n" })
                {
                    var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + nl + "<game_text><langs>" + nl);
                    foreach (var langGroup in textAsset.Rules.GroupBy(r => r.Language))
                    {
                        sb.Append('<').Append(langGroup.Key).Append('>').Append(nl);
                        foreach (var tagGroup in langGroup.GroupBy(r => r.Tag))
                        {
                            sb.Append("  <").Append(tagGroup.Key).Append('>');
                            if (langGroup.Key == "tr" && tagGroup.Key == "options_acc_camera_exp_01")
                                sb.Append("O d\u00fc\u011fmesi kameray\u0131 s\u0131f\u0131rlamana olanak verir." + nl + "O d\u00fc\u011fmesini bas\u0131l\u0131 tutmak ayn\u0131 zamanda sol");
                            else if ((langGroup.Key == "us" || langGroup.Key == "en") && tagGroup.Key == "options_acc_camera_exp_01")
                                sb.Append("Lets you recenter the camera by tapping the O button." + nl + "Holding down the O button also lets you move the camera with the left stick.");
                            else
                                sb.Append(string.Join(" | ", tagGroup.Select(r => "prefix" + r.Find + "suffix")));
                            sb.Append("</").Append(tagGroup.Key).Append('>').Append(nl);
                        }
                        sb.Append("</").Append(langGroup.Key).Append('>').Append(nl);
                    }
                    sb.Append("</langs></game_text>").Append(nl);

                    var patched = ControllerPrompts.ApplyTextRules(sb.ToString(), textAsset.Rules);
                    Assert.Contains("tapping the B button." + nl + "Holding down the B button", patched);
                    Assert.DoesNotContain("O button", patched);
                    Assert.Contains("B d\u00fc\u011fmesi kameray\u0131", patched);
                    Assert.Contains(nl + "B d\u00fc\u011fmesini bas\u0131l\u0131", patched);
                    Assert.DoesNotContain("O d\u00fc\u011fmesi", patched);
                    Assert.DoesNotContain(">prefixL2suffix", patched);
                    Assert.DoesNotContain(">prefixR2suffix", patched);
                }
            }
        }

        [Fact]
        public void ShippedBundlePatchesRealVerifiedGameTextXmlIfPresentLocally()
        {
            var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var candidates = new[]
            {
                Path.Combine(repoRoot, "work", "dev", "Build", "RunHybrid", "app0", "data", "common", "game_text.xml"),
                @"E:\GamesPS5\Games\PPSA21564-app0\data\common\game_text.xml",
            };

            foreach (var sourcePath in candidates)
            {
                if (!File.Exists(sourcePath)) continue;

                var tempRoot = Path.Combine(_root, "real-" + Guid.NewGuid().ToString("N"));
                var app0Xml = Path.Combine(tempRoot, "Build", "RunHybrid", "app0", "data", "common", "game_text.xml");
                Directory.CreateDirectory(Path.GetDirectoryName(app0Xml)!);
                File.Copy(sourcePath, app0Xml);

                var textOnlyBundle = new ControllerPrompts.PromptBundle(
                    Array.Empty<ControllerPrompts.PromptAsset>(),
                    ControllerPrompts.Bundle.Texts);

                var res = ControllerPrompts.Sync(tempRoot, ControllerPrompts.Xbox, null, textOnlyBundle);
                Assert.Equal(1, res.TextsApplied);
                Assert.Equal(0, res.Skipped);

                var overlaid = Path.Combine(tempRoot, "mods", "data", "common", "game_text.xml");
                Assert.True(File.Exists(overlaid));

                var doc = new System.Xml.XmlDocument();
                doc.Load(overlaid);
                foreach (var lang in new[] { "us", "en" })
                {
                    var el = doc.SelectSingleNode($"//langs/{lang}/options_acc_camera_exp_01");
                    Assert.NotNull(el);
                    Assert.Contains("tapping the B button.", el!.InnerText);
                    Assert.Contains("Holding down the B button", el.InnerText);
                    Assert.DoesNotContain("O button", el.InnerText);
                }
                var trEl = doc.SelectSingleNode("//langs/tr/options_acc_camera_exp_01");
                Assert.NotNull(trEl);
                Assert.Contains("B d\u00fc\u011fmesi", trEl!.InnerText);
                Assert.Contains("B d\u00fc\u011fmesini", trEl.InnerText);
                Assert.DoesNotContain("O d\u00fc\u011fmesi", trEl.InnerText);

                var psRes = ControllerPrompts.Sync(tempRoot, ControllerPrompts.PlayStation, null, textOnlyBundle);
                Assert.Equal(1, psRes.Removed);
                Assert.False(File.Exists(overlaid));
            }
        }

        [Fact]
        public void TextPatchingReplacesOnlyButtonTokensAndPreservesFormatting()
        {
            var sampleXml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<game_text><langs>\r\n" +
                "<us>\r\n" +
                "  <space_menu_level_palace_circle>Lost Circle Void</space_menu_level_palace_circle>\r\n" +
                "  <options_acc_camera_exp_01>Lets you recenter the camera by tapping the O button. \nHolding down the O button also lets you move the camera \nwith the left stick. </options_acc_camera_exp_01>\r\n" +
                "  <options_acc_doublepush_exp_02>Change dual input operation such as L2+R2 to single input operation.</options_acc_doublepush_exp_02>\r\n" +
                "  <options_acc_hold_exp_02>Change long hold operation such as R2 to short press or toggle operation.</options_acc_hold_exp_02>\r\n" +
                "</us>\r\n" +
                "<ja>\r\n" +
                "  <vip_character_Pyramid_Head_header>\u25b3\u69d8</vip_character_Pyramid_Head_header>\r\n" +
                "  <options_acc_camera_exp_01>\u3007\u30dc\u30bf\u30f3\u3067\u30ab\u30e1\u30e9\u306e\u5411\u304d\u3092\u30ea\u30bb\u30c3\u30c8\u3057\u307e\u3059</options_acc_camera_exp_01>\r\n" +
                "</ja>\r\n" +
                "</langs></game_text>\r\n";

            var rules = new[]
            {
                new ControllerPrompts.TextRule("us", "options_acc_camera_exp_01", " O ", " B "),
                new ControllerPrompts.TextRule("us", "options_acc_doublepush_exp_02", "L2", "LT"),
                new ControllerPrompts.TextRule("us", "options_acc_doublepush_exp_02", "R2", "RT"),
                new ControllerPrompts.TextRule("us", "options_acc_hold_exp_02", "R2", "RT"),
                new ControllerPrompts.TextRule("ja", "options_acc_camera_exp_01", "\u3007", "B"),
            };

            var rawBytes = Encoding.UTF8.GetBytes(sampleXml);
            var originalPath = Path.Combine(_root, "Build", "RunHybrid", "app0", "data", "common", "game_text.xml");
            Directory.CreateDirectory(Path.GetDirectoryName(originalPath)!);
            File.WriteAllBytes(originalPath, rawBytes);

            var textAsset = new ControllerPrompts.TextAsset("data/common/game_text.xml",
                SHA256.Create().ComputeHash(rawBytes), rules);
            var bundle = new ControllerPrompts.PromptBundle(
                Array.Empty<ControllerPrompts.PromptAsset>(),
                new[] { textAsset });

            var xboxResult = ControllerPrompts.Sync(_root, ControllerPrompts.Xbox, null, bundle);
            Assert.Equal(1, xboxResult.TextsApplied);

            var patched = File.ReadAllText(ModPath("data/common/game_text.xml"), Encoding.UTF8);
            Assert.Contains("tapping the B button.", patched);
            Assert.Contains("Holding down the B button", patched);
            Assert.Contains("such as LT+RT", patched);
            Assert.Contains("such as RT to short press", patched);
            Assert.Contains("B\u30dc\u30bf\u30f3", patched);
            Assert.Contains("Lost Circle Void", patched);
            Assert.Contains("\u25b3\u69d8", patched);
            Assert.Contains("\r\n", patched);
            Assert.Equal(rawBytes, File.ReadAllBytes(originalPath));

            var psResult = ControllerPrompts.Sync(_root, ControllerPrompts.PlayStation, null, bundle);
            Assert.Equal(1, psResult.Removed);
            Assert.False(File.Exists(ModPath("data/common/game_text.xml")));
            Assert.False(Directory.Exists(Path.Combine(_root, "mods")));
        }

        [Fact]
        public void UnknownTextBuildIsSafelySkippedAndUserTextModIsPreserved()
        {
            var rel = "data/common/game_text.xml";
            var originalPath = Path.Combine(_root, "Build", "RunHybrid", "app0", "data", "common", "game_text.xml");
            Directory.CreateDirectory(Path.GetDirectoryName(originalPath)!);
            File.WriteAllText(originalPath, "<game_text/>");

            var asset = new ControllerPrompts.TextAsset(rel, new byte[32], Array.Empty<ControllerPrompts.TextRule>());
            var bundle = new ControllerPrompts.PromptBundle(Array.Empty<ControllerPrompts.PromptAsset>(), new[] { asset });

            var res = ControllerPrompts.Sync(_root, ControllerPrompts.Xbox, null, bundle);
            Assert.Equal(0, res.TextsApplied);
            Assert.Equal(1, res.Skipped);
            Assert.False(File.Exists(ModPath(rel)));

            // User-modified game_text.xml in mods/ is never overwritten or removed
            var userMod = ModPath(rel);
            Directory.CreateDirectory(Path.GetDirectoryName(userMod)!);
            var userBytes = Encoding.UTF8.GetBytes("<custom_user_text/>");
            File.WriteAllBytes(userMod, userBytes);

            var matchingAsset = new ControllerPrompts.TextAsset(rel,
                SHA256.Create().ComputeHash(File.ReadAllBytes(originalPath)),
                Array.Empty<ControllerPrompts.TextRule>());
            var bundle2 = new ControllerPrompts.PromptBundle(Array.Empty<ControllerPrompts.PromptAsset>(), new[] { matchingAsset });
            var res2 = ControllerPrompts.Sync(_root, ControllerPrompts.Xbox, null, bundle2);
            Assert.Equal(0, res2.TextsApplied);
            Assert.Equal(userBytes, File.ReadAllBytes(userMod));

            ControllerPrompts.Sync(_root, ControllerPrompts.PlayStation, null, bundle2);
            Assert.Equal(userBytes, File.ReadAllBytes(userMod));
        }
    }
}
