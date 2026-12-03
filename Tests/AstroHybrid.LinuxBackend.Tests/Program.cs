using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AstroHybrid.App.Avalonia.Services;
using AstroHybrid.Tests;

foreach (bool fullscreen in new[] { false, true })
{
    var display = Backend.DisplayArguments(new AppSettings { Width = 3440, Height = 1440, Fullscreen = fullscreen });
    if (!display.SequenceEqual(new[]
        {
            "--env", "KYTY_GPU_WIDTH", "3440",
            "--env", "KYTY_GPU_HEIGHT", "1440",
            "--env", "KYTY_GPU_FULLSCREEN", fullscreen ? "1" : "0",
        }))
        throw new Exception("Incorrect display arguments");
}
if (!OperatingSystem.IsLinux())
{
    Console.WriteLine("Display argument checks passed. Process lifecycle checks require Linux.");
    return;
}
var root = Directory.CreateTempSubdirectory("astrohybrid-backend-test-").FullName;
try
{
    DisplaySizeTests.Check();
    var scripts = Path.Combine(root, "Tools", "linux");
    Directory.CreateDirectory(scripts);
    var backend = new Backend(root);
    Directory.CreateDirectory(Path.Combine(backend.HybridDirectory, "libs"));
    foreach (var name in new[] { "AstroBot", "libs/kyty_gpu.so", "libs/libAstroHybridHost.prx" })
        File.WriteAllText(Path.Combine(backend.HybridDirectory, name), "");
    var settings = new AppSettings { GamePath = root, DirectAudio = false, DsSpeakerVolume = 35, Fixed1080p = true };
    backend.StartGame(settings);
    if (backend.GameRunning || !backend.StatusMessage.Contains("does not support Fixed 1080p"))
        throw new Exception("An unsupported game executable should report the fixed resolution mismatch");

    var (original, patched) = RenderResolutionFixture.Create();
    var originalFile = Path.Combine(backend.HybridDirectory, "AstroBot");
    File.WriteAllBytes(originalFile, original);
    var originalMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    File.SetUnixFileMode(originalFile, originalMode);
    File.WriteAllText(backend.Script, """
import sys
import threading

def emit(stream, prefix):
    for n in range(2000):
        print(f"{prefix}{n}", file=stream, flush=True)

if sys.argv[1] == "run":
    assert sys.argv[sys.argv.index("--exe") + 1] == "AstroBot-Fixed1080p"
    i = sys.argv.index("ASTROHYBRID_DS_SPEAKER_VOLUME")
    assert sys.argv[i+1] == "35"
    assert sys.argv[sys.argv.index("KYTY_GPU_WIDTH")+1] == "1920"
    assert sys.argv[sys.argv.index("KYTY_GPU_WINDOW_WIDTH")+1] == "1280"
    assert sys.argv[sys.argv.index("KYTY_GPU_WINDOW_HEIGHT")+1] == "720"
    print("final stdout", flush=True)
    print("final stderr", file=sys.stderr, flush=True)
    sys.exit(17)
a = threading.Thread(target=emit, args=(sys.stdout, "out-"))
b = threading.Thread(target=emit, args=(sys.stderr, "err-"))
a.start()
b.start()
a.join()
b.join()
""");

    var output = new ConcurrentQueue<string>();
    var states = new ConcurrentQueue<bool>();
    backend.GameOutput += output.Enqueue;
    var exited = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    backend.GameRunningChanged += running =>
    {
        states.Enqueue(running);
        if (!running) exited.TrySetResult(true);
    };
    backend.StartGame(settings);
    await exited.Task.WaitAsync(TimeSpan.FromSeconds(10));
    if (backend.GameRunning || backend.StatusMessage != "Game exited (code 17)")
        throw new Exception("Incorrect game exit state: " + backend.StatusMessage);
    if (!states.SequenceEqual(new[] { true, false }))
        throw new Exception("Invalid game state transition");
    if (!output.Contains("final stdout") || !output.Contains("final stderr"))
        throw new Exception("Final process output was lost");
    string destination = Path.Combine(backend.HybridDirectory, "AstroBot-Fixed1080p");
    if (!File.ReadAllBytes(destination).SequenceEqual(patched) || File.GetUnixFileMode(destination) != originalMode ||
        !File.ReadAllBytes(originalFile).SequenceEqual(original))
        throw new Exception("The generated executable or its file permissions are incorrect");

    var result = await backend.CheckAsync(root).WaitAsync(TimeSpan.FromSeconds(10));
    var lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
    if (!result.Success || lines.Length != 4000 || lines.Distinct().Count() != 4000)
        throw new Exception("Concurrent setup output was lost or corrupted");
    FsrProviderTests.Run();
    Console.WriteLine("Linux backend regression checks passed.");
}
finally { Directory.Delete(root, true); }
