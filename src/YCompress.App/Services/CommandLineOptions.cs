using System.Globalization;
using YCompress.Models;

namespace YCompress.Services;

public enum CliMode
{
    None = 0,
    Open,
    Extract,
    Create,
    Test,
    Register,
    Unregister,
    Help
}

public sealed class CommandLineOptions
{
    public CliMode Mode { get; set; }
    public string? Archive { get; set; }
    public string? Output { get; set; }
    public string? Password { get; set; }
    public List<string> Sources { get; } = new();
    public bool Silent { get; set; }
    public bool ExtractHere { get; set; }
    public int? Level { get; set; }
    public long? VolumeSize { get; set; }
    public OverwritePolicy Overwrite { get; set; } = OverwritePolicy.Ask;
    public string? ParseError { get; set; }

    public bool HasArguments => Mode != CliMode.None;

    public static CommandLineOptions Parse(string[] args)
    {
        var options = new CommandLineOptions();
        if (args.Length == 0) return options;

        for (int i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            var lower = arg.ToLowerInvariant();

            switch (lower)
            {
                case "-x":
                case "--extract":
                    options.Mode = CliMode.Extract;
                    options.Archive = NextValue(args, ref i, options, "-x");
                    break;

                case "-a":
                case "--add":
                    options.Mode = CliMode.Create;
                    while (i + 1 < args.Length && !IsSwitch(args[i + 1]))
                        options.Sources.Add(args[++i]);
                    break;

                case "-t":
                case "--test":
                    options.Mode = CliMode.Test;
                    options.Archive = NextValue(args, ref i, options, "-t");
                    break;

                case "-o":
                case "--output":
                    options.Output = NextValue(args, ref i, options, "-o");
                    break;

                case "-p":
                case "--password":
                    options.Password = NextValue(args, ref i, options, "-p");
                    break;

                case "-l":
                case "--level":
                {
                    var value = NextValue(args, ref i, options, "-l");
                    if (value != null)
                    {
                        if (int.TryParse(value, out var level) && level >= 0 && level <= 9)
                            options.Level = level;
                        else
                            options.ParseError = "压缩级别必须是 0 到 9 之间的数字。";
                    }
                    break;
                }

                case "-v":
                case "--volume":
                {
                    var value = NextValue(args, ref i, options, "-v");
                    if (value != null)
                    {
                        var size = ParseSize(value);
                        if (size > 0) options.VolumeSize = size;
                        else options.ParseError = "分卷大小格式不正确，例如 100m、1g。";
                    }
                    break;
                }

                case "-silent":
                    options.Silent = true;
                    break;

                case "-here":
                    options.ExtractHere = true;
                    break;

                case "-overwrite":
                    options.Overwrite = OverwritePolicy.Overwrite;
                    break;

                case "-skip":
                    options.Overwrite = OverwritePolicy.Skip;
                    break;

                case "-rename":
                    options.Overwrite = OverwritePolicy.Rename;
                    break;

                case "-register":
                    options.Mode = CliMode.Register;
                    break;

                case "-unregister":
                    options.Mode = CliMode.Unregister;
                    break;

                case "-h":
                case "-help":
                case "--help":
                case "-?":
                    options.Mode = CliMode.Help;
                    break;

                default:
                    if (arg.StartsWith("-", StringComparison.Ordinal))
                    {
                        options.ParseError ??= $"未知参数：{arg}";
                    }
                    else if (options.Mode == CliMode.Create)
                    {
                        options.Sources.Add(arg);
                    }
                    else if (options.Mode is CliMode.Extract or CliMode.Test && options.Archive == null)
                    {
                        options.Archive = arg;
                    }
                    else if (options.Mode == CliMode.None)
                    {
                        options.Mode = CliMode.Open;
                        options.Archive = arg;
                    }
                    else
                    {
                        options.ParseError ??= $"无法识别的参数：{arg}";
                    }
                    break;
            }
        }

        Validate(options);
        return options;
    }

    private static void Validate(CommandLineOptions options)
    {
        if (options.ParseError != null) return;

        switch (options.Mode)
        {
            case CliMode.Extract:
                if (string.IsNullOrWhiteSpace(options.Archive))
                    options.ParseError = "缺少要解压的压缩包路径。";
                break;
            case CliMode.Test:
                if (string.IsNullOrWhiteSpace(options.Archive))
                    options.ParseError = "缺少要测试的压缩包路径。";
                break;
            case CliMode.Create:
                if (options.Sources.Count == 0)
                    options.ParseError = "缺少要压缩的文件或文件夹。";
                else if (options.Silent && string.IsNullOrWhiteSpace(options.Output))
                    options.ParseError = "缺少 -o 输出文件。";
                break;
            case CliMode.None:
                if (options.Silent)
                    options.ParseError = "静默模式需要指定 -x、-a 或 -t。";
                break;
        }
    }

    private static string? NextValue(string[] args, ref int index, CommandLineOptions options, string switchName)
    {
        if (index + 1 >= args.Length || IsSwitch(args[index + 1]))
        {
            options.ParseError ??= $"{switchName} 缺少参数。";
            return null;
        }
        return args[++index];
    }

    private static bool IsSwitch(string arg) =>
        arg.Length > 1 && arg[0] == '-' && !char.IsDigit(arg[1]) && arg != "-";

    public static long ParseSize(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        text = text.Trim().ToLowerInvariant().Replace(" ", "");
        long multiplier = 1;
        if (text.EndsWith("k")) { multiplier = 1024L; text = text[..^1]; }
        else if (text.EndsWith("m")) { multiplier = 1024L * 1024; text = text[..^1]; }
        else if (text.EndsWith("g")) { multiplier = 1024L * 1024 * 1024; text = text[..^1]; }
        else if (text.EndsWith("b")) { text = text[..^1]; }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || value <= 0)
            return 0;
        return (long)(value * multiplier);
    }
}
