using Extras.Core.MakeMkv;

namespace Extras.Core.Tests.MakeMkv;

/// <summary>
/// Stands in for makemkvcon: replies to each command with canned output, and for <c>mkv</c> can
/// write a file into the output folder the way MakeMKV does.
/// </summary>
internal sealed class FakeMakeMkv : IMakeMkvRunner
{
    public List<IReadOnlyList<string>> Calls { get; } = [];

    public Func<IReadOnlyList<string>, IEnumerable<string>> Reply { get; set; } = _ => [];

    /// <summary>For <c>mkv</c>: called with the title number and output folder before the reply is sent.</summary>
    public Action<int, string>? OnRip { get; set; }

    public Task<int> RunAsync(IReadOnlyList<string> arguments, Action<string> onLine, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add(arguments);
        var mkv = arguments.ToList().IndexOf("mkv");
        if (mkv >= 0)
            OnRip?.Invoke(int.Parse(arguments[mkv + 2]), arguments[mkv + 3]);

        foreach (var line in Reply(arguments))
        {
            cancellationToken.ThrowIfCancellationRequested();
            onLine(line);
        }

        return Task.FromResult(0);
    }

    /// <summary>makemkvcon -r info disc:9999 on a Mac with an empty BU40N drive, recorded 2026-12-14.</summary>
    public static readonly string[] RealDriveListNoDisc =
    [
        """MSG:1005,0,1,"MakeMKV v1.18.3 darwin(arm64-release) started","%1 started","MakeMKV v1.18.3 darwin(arm64-release)" """.TrimEnd(),
        """MSG:2010,0,1,"Optical drive \"BD-RE HL-DT-ST BD-RE BU40N 1.03 SERIAL12345d\" opened in OS access mode.","Optical drive \"%1\" opened in OS access mode.","BD-RE HL-DT-ST BD-RE BU40N 1.03 SERIAL12345d" """.TrimEnd(),
        """MSG:5075,131072,2,"The new version 2.1.0 is available for download at http://www.makemkv.com/download/","The new version %1 is available for download at %2","2.1.0","http://www.makemkv.com/download/" """.TrimEnd(),
        """DRV:0,0,999,0,"BD-RE HL-DT-ST BD-RE BU40N 1.03 SERIAL12345","","" """.TrimEnd(),
        """DRV:1,256,999,0,"","","" """.TrimEnd(),
        """DRV:2,256,999,0,"","","" """.TrimEnd(),
        """DRV:15,256,999,0,"","","" """.TrimEnd(),
        """MSG:5010,0,0,"Failed to open disc","Failed to open disc" """.TrimEnd(),
        "TCOUNT:0",
    ];

    /// <summary>A drive list with a disc in drive 0 (same shape as the recording).</summary>
    public static readonly string[] DriveListWithDisc =
    [
        """DRV:0,2,999,1,"BD-RE HL-DT-ST BD-RE BU40N 1.03 SERIAL12345","APOLLO_13","/dev/rdisk4" """.TrimEnd(),
        """DRV:1,256,999,0,"","","" """.TrimEnd(),
    ];

    /// <summary>A synthetic DVD scan: the film, two extras, a play-all and a menu clip.</summary>
    public static string[] Scan(params (int Index, string Duration, string Segments, string Size)[] titles)
    {
        var lines = new List<string>
        {
            """MSG:1005,0,1,"MakeMKV v1.18.3 darwin(arm64-release) started","%1 started","MakeMKV v1.18.3 darwin(arm64-release)" """.TrimEnd(),
            "PRGV:0,0,65536",
            "PRGV:16384,32768,65536",
            $"TCOUNT:{titles.Length}",
            """CINFO:1,6206,"DVD disc" """.TrimEnd(),
            """CINFO:2,0,"Apollo 13" """.TrimEnd(),
            """CINFO:32,0,"APOLLO_13" """.TrimEnd(),
        };
        foreach (var (index, duration, segments, size) in titles)
        {
            lines.Add($"""TINFO:{index},8,0,"12" """.TrimEnd());
            lines.Add($"""TINFO:{index},9,0,"{duration}" """.TrimEnd());
            lines.Add($"""TINFO:{index},11,0,"{size}" """.TrimEnd());
            lines.Add($"""TINFO:{index},16,0,"{index:00}.mpls" """.TrimEnd());
            lines.Add($"""TINFO:{index},26,0,"{segments}" """.TrimEnd());
            lines.Add($"""TINFO:{index},27,0,"APOLLO_13_t{index:00}.mkv" """.TrimEnd());
            lines.Add($"""SINFO:{index},0,1,6201,"Video" """.TrimEnd());
            lines.Add($"""SINFO:{index},0,19,0,"720x480" """.TrimEnd());
        }

        lines.Add("PRGV:65536,65536,65536");
        return lines.ToArray();
    }

    /// <summary>
    /// A rip as makemkvcon reports it: three tasks (finding the drive, reading the disc's
    /// structure again, saving the title), each with its own total running from 0 to 65536.
    /// </summary>
    public static readonly string[] RipSucceeded =
    [
        """PRGT:5018,0,"Scanning CD-ROM devices" """.TrimEnd(),
        """PRGC:5018,0,"Scanning CD-ROM devices" """.TrimEnd(),
        "PRGV:0,0,65536",
        "PRGV:65536,65536,65536",
        """PRGT:3404,0,"Opening Blu-ray disc" """.TrimEnd(),
        """PRGC:3400,0,"Processing AV clips" """.TrimEnd(),
        "PRGV:0,0,65536",
        "PRGV:40000,30000,65536",
        "PRGV:65536,65536,65536",
        """PRGT:5024,0,"Saving all titles to MKV files" """.TrimEnd(),
        """PRGC:5017,0,"Saving to MKV file" """.TrimEnd(),
        "PRGV:0,0,65536",
        "PRGV:30000,32768,65536",
        "PRGV:65536,65536,65536",
        """MSG:5036,260,1,"Copy complete. 1 titles saved.","Copy complete. %1 titles saved.","1" """.TrimEnd(),
    ];

    /// <summary>
    /// makemkvcon -r mkv on a Mac when the drive had dropped out of sight, recorded 2026-12-15
    /// (a second after the previous title's rip ended).
    /// </summary>
    public static readonly string[] RipNoDrive =
    [
        """MSG:1005,0,1,"MakeMKV v1.18.3 darwin(arm64-release) started","%1 started","MakeMKV v1.18.3 darwin(arm64-release)" """.TrimEnd(),
        """PRGT:5018,0,"Scanning CD-ROM devices" """.TrimEnd(),
        """PRGC:5018,0,"Scanning CD-ROM devices" """.TrimEnd(),
        "PRGV:0,0,65536",
        "PRGV:65536,65536,65536",
        """MSG:5042,0,0,"The program can't find any usable optical drives.","The program can't find any usable optical drives." """.TrimEnd(),
        """DRV:0,256,999,0,"","","" """.TrimEnd(),
        """DRV:1,256,999,0,"","","" """.TrimEnd(),
        """DRV:15,256,999,0,"","","" """.TrimEnd(),
        "PRGV:0,65536,65536",
        "PRGV:0,0,65536",
        """MSG:5010,0,0,"Failed to open disc","Failed to open disc" """.TrimEnd(),
    ];

    /// <summary>The drive list while the drive is out of sight: every slot empty.</summary>
    public static readonly string[] DriveListNoDrive =
    [
        """DRV:0,256,999,0,"","","" """.TrimEnd(),
        """DRV:1,256,999,0,"","","" """.TrimEnd(),
        """MSG:5010,0,0,"Failed to open disc","Failed to open disc" """.TrimEnd(),
    ];

    public static readonly string[] RipFailed =
    [
        """MSG:2003,0,3,"Error 'Scsi error - MEDIUM ERROR:L-EC UNCORRECTABLE ERROR' occurred while reading","Error '%1' occurred while reading '%2' at offset '%3'" """.TrimEnd(),
        """MSG:5037,516,2,"Copy complete. 0 titles saved, 1 failed.","Copy complete. %1 titles saved, %2 failed.","0","1" """.TrimEnd(),
    ];
}
