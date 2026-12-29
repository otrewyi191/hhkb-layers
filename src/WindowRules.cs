using System;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

namespace HHKB
{
    public enum MatchMode { Global, Manual, Automatic }
    public enum MatchKind { Application, Website, Title, TitleSegment }

    // Only a foreground snapshot is needed. Never persist a browsing or window history.
    internal sealed class WindowContext
    {
        internal readonly IntPtr Handle;
        internal readonly string App, Title;
        internal readonly Uri Page;
        internal readonly string Tab;
        internal readonly bool Pending;
        internal bool Chrome { get { return String.Equals(App,"chrome.exe",StringComparison.OrdinalIgnoreCase); } }
        internal static readonly WindowContext Empty = new WindowContext("","");
        internal static readonly WindowContext Resolving = new WindowContext("","",pending:true);
        internal WindowContext(string app, string title, Uri page = null, IntPtr handle = default(IntPtr), bool pending=false, string tab=null)
        {
            Handle = handle;
            App = app;
            Title = title;
            Page = page;
            Pending = pending;
            Tab = tab;
        }
    }

    public sealed class WindowRule
    {
        [XmlAttribute] public MatchKind Kind;
        [XmlAttribute] public string Value;
        Uri site;
        static readonly string[] separators = { " - ", " – ", " — ", " | ", " · ", " • " };
        internal static readonly string[] Labels = { "应用进程", "网页域名或路径", "标题包含", "标题完整片段" };
        public WindowRule() {}
        internal WindowRule(MatchKind kind, string value)
        {
            Kind = kind;
            Value = value;
            Validate();
        }
        public override string ToString() { return Labels[(int)Kind] + "    " + Value; }

        // Ignore URL query strings and fragments. A prefix ends at a path component boundary.
        internal static Uri ParsePage(string address)
        {
            if (String.IsNullOrWhiteSpace(address) || address.Length > 8192) return null;
            string candidate = address.Trim().Split('?', '#')[0];
            if (candidate.IndexOf("://",StringComparison.Ordinal) < 0) candidate = "https://" + candidate;
            Uri parsed;
            if (!Uri.TryCreate(candidate,UriKind.Absolute,out parsed) ||
                (parsed.Scheme != "http" && parsed.Scheme != "https") || parsed.UserInfo != "" ||
                parsed.HostNameType == UriHostNameType.Unknown || parsed.HostNameType == UriHostNameType.Basic)
                return null;
            try { if (parsed.IdnHost.Length == 0) return null; }
            catch (UriFormatException) { return null; }
            return parsed;
        }

        internal void Validate()
        {
            Value = (Value ?? "").Trim();
            if (Value.Length == 0 || Value.Length > 512 || Value.Any(Char.IsControl))
                throw new InvalidDataException("请填写有效的匹配条件（最多 512 个字符）。");
            if (Kind == MatchKind.Application)
            {
                string exe = Path.GetFileName(Value.Trim('"'));
                if (String.IsNullOrEmpty(exe) || exe.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new InvalidDataException("请填写进程名，如 Code.exe。");
                Value = exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) ? exe : exe + ".exe";
            }
            if (Kind == MatchKind.Website)
            {
                site = ParsePage(Value);
                if (site == null || Value.Contains("*") || Value.Contains("\\") || site.HostNameType == UriHostNameType.IPv6)
                    throw new InvalidDataException("请填写域名或网页路径，如 github.com/team。无需 *，不支持 IPv6 地址。");
                Value = site.IdnHost.TrimEnd('.') + (site.IsDefaultPort ? "" : ":" + site.Port) + site.AbsolutePath.TrimEnd('/');
                site = ParsePage(Value);
                if (site == null) throw new InvalidDataException("无法识别该网页地址。");
            }
        }

        internal int Score(WindowContext focus)
        {
            const StringComparison ignore = StringComparison.OrdinalIgnoreCase;
            if (Kind == MatchKind.Application) return String.Equals(focus.App,Value,ignore) ? 1 : 0;
            if (Kind == MatchKind.Title) return focus.Title.IndexOf(Value,ignore) >= 0 ? 1000 + Value.Length : 0;
            if (Kind == MatchKind.TitleSegment)
                return focus.Title.Split(separators,StringSplitOptions.RemoveEmptyEntries)
                    .Any(part => String.Equals(part.Trim(),Value,ignore)) ? 2000 + Value.Length : 0;
            if (focus.Page == null) return 0;
            if (site == null) Validate();
            if (!site.IsDefaultPort && site.Port != focus.Page.Port) return 0;
            string host = focus.Page.IdnHost.TrimEnd('.');
            if (!String.Equals(host,site.IdnHost,ignore) &&
                !(site.HostNameType == UriHostNameType.Dns && host.EndsWith("." + site.IdnHost,ignore))) return 0;
            string prefix = site.AbsolutePath.TrimEnd('/');
            string path = focus.Page.AbsolutePath;
            if (prefix.Length > 0 && path != prefix && !path.StartsWith(prefix + "/",StringComparison.Ordinal)) return 0;
            return (prefix.Length == 0 ? 3000 : 5000) + Value.Length;
        }
    }
}
