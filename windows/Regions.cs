using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;

namespace Zexian
{
    // Recognition is deliberately conservative. A second, conflicting country
    // disqualifies the entire name, including a conflict with a flag.
    internal static class Regions
    {
        private const string Data = @"
US|美国|美國|美西|美东|美中|洛杉矶|洛杉磯|西雅图|纽约|紐約|旧金山|圣何塞|芝加哥|达拉斯|硅谷|美国加州|拉斯维加斯|波特兰|迈阿密|弗吉尼亚|凤凰城|亚特兰大|波士顿|圣克拉拉|United States of America|United States|America|Los Angeles|Seattle|New York|San Jose|San Francisco|Chicago|Dallas|Las Vegas|Silicon Valley|California|Miami|Virginia|USA|LAX|SFO|SJC|NYC|SEA
JP|日本|东京|東京|大阪|名古屋|埼玉|福冈|神奈川|横滨|札幌|Japan|Tokyo|Osaka|Nagoya|Fukuoka|NRT|HND|KIX|JPN
HK|香港|中国香港|中國香港|香江|Hong Kong|HongKong|HKG
SG|新加坡|狮城|獅城|新加波|Singapore|SIN|SGP
TW|台湾|台灣|臺灣|中国台湾|中國台灣|中國臺灣|台北|臺北|台中|高雄|新北|Taiwan|Taipei|Kaohsiung|TPE|TWN
KR|韩国|韓國|南韩|南韓|首尔|首爾|釜山|仁川|South Korea|Korea|Seoul|Busan|KOR|ICN
GB|英国|英國|伦敦|倫敦|曼彻斯特|英格兰|United Kingdom|Great Britain|Britain|England|London|Manchester|UK|GBR|LHR
CA|加拿大|多伦多|多倫多|温哥华|溫哥華|蒙特利尔|Canada|Toronto|Vancouver|Montreal|CAN|YVR|YYZ
AU|澳大利亚|澳大利亞|澳洲|悉尼|雪梨|墨尔本|布里斯班|珀斯|Australia|Sydney|Melbourne|Brisbane|Perth|AUS|SYD
DE|德国|德國|法兰克福|法蘭克福|柏林|慕尼黑|杜塞尔多夫|Germany|Deutschland|Frankfurt|Berlin|Munich|DEU|FRA
FR|法国|法國|巴黎|马赛|France|Paris|Marseille|CDG
NL|荷兰|荷蘭|阿姆斯特丹|鹿特丹|Netherlands|Holland|Amsterdam|NLD|AMS
MO|澳门|澳門|中国澳门|中國澳門|Macao|Macau|MAC
MY|马来西亚|馬來西亞|马来|大马|吉隆坡|Malaysia|Kuala Lumpur|MYS|KUL
TH|泰国|泰國|曼谷|清迈|Thailand|Bangkok|THA|BKK
VN|越南|胡志明|河内|河內|Vietnam|Viet Nam|Hanoi|Ho Chi Minh|VNM
ID|印度尼西亚|印度尼西亞|印尼|雅加达|雅加達|巴厘岛|Indonesia|Jakarta|Bali|IDN
IN|印度|孟买|孟買|新德里|班加罗尔|海得拉巴|钦奈|India|Mumbai|Delhi|Bangalore|Chennai|IND
PH|菲律宾|菲律賓|马尼拉|Philippines|Manila|PHL
TR|土耳其|伊斯坦布尔|伊斯坦堡|Turkey|Türkiye|Turkiye|Istanbul|TUR
RU|俄罗斯|俄羅斯|俄国|莫斯科|圣彼得堡|海参崴|西伯利亚|Russia|Moscow|Saint Petersburg|Vladivostok|RUS
BR|巴西|圣保罗|聖保羅|里约热内卢|Brazil|Sao Paulo|São Paulo|BRA
IT|意大利|義大利|米兰|米蘭|罗马|Italy|Milan|Rome|ITA
ES|西班牙|马德里|巴塞罗那|Spain|Madrid|Barcelona|ESP
CH|瑞士|苏黎世|蘇黎世|日内瓦|Switzerland|Zurich|Geneva|CHE
SE|瑞典|斯德哥尔摩|Sweden|Stockholm|SWE
NO|挪威|奥斯陆|Norway|Oslo|NOR
FI|芬兰|芬蘭|赫尔辛基|Finland|Helsinki|FIN
DK|丹麦|丹麥|哥本哈根|Denmark|Copenhagen|DNK
AT|奥地利|奧地利|维也纳|Austria|Vienna|AUT
BE|比利时|比利時|布鲁塞尔|Belgium|Brussels|BEL
PL|波兰|波蘭|华沙|Poland|Warsaw|POL
IE|爱尔兰|愛爾蘭|都柏林|Ireland|Dublin|IRL
PT|葡萄牙|里斯本|Portugal|Lisbon|PRT
IL|以色列|特拉维夫|Israel|Tel Aviv|ISR
AE|阿联酋|阿聯酋|迪拜|杜拜|阿布扎比|United Arab Emirates|Dubai|Abu Dhabi|UAE|ARE
SA|沙特阿拉伯|沙特|利雅得|Saudi Arabia|Riyadh|SAU
AR|阿根廷|布宜诺斯艾利斯|Argentina|Buenos Aires|ARG
MX|墨西哥|Mexico|MEX
CL|智利|圣地亚哥|Chile|Santiago|CHL
NZ|新西兰|新西蘭|紐西蘭|奥克兰|New Zealand|Auckland|NZL
ZA|南非|约翰内斯堡|开普敦|South Africa|Cape Town|Johannesburg|ZAF
EG|埃及|开罗|Egypt|Cairo|EGY
CN|中国大陆|中國大陸|中国内地|内地|大陆|中国|中國|北京|上海|深圳|广州|杭州|重庆|南京|青岛|China|Beijing|Shanghai|Guangzhou|Shenzhen|CHN
UA|乌克兰|烏克蘭|基辅|Ukraine|Kyiv|Kiev|UKR
HU|匈牙利|布达佩斯|Hungary|Budapest|HUN
RO|罗马尼亚|羅馬尼亞|布加勒斯特|Romania|Bucharest|ROU
CZ|捷克|布拉格|Czech Republic|Czechia|Prague|CZE
LU|卢森堡|盧森堡|Luxembourg|LUX
IS|冰岛|冰島|Iceland|ISL
GR|希腊|希臘|雅典|Greece|Athens|GRC
BG|保加利亚|Bulgaria|BGR
KZ|哈萨克斯坦|哈萨克|Kazakhstan|KAZ
PK|巴基斯坦|Pakistan|PAK
BD|孟加拉国|孟加拉|Bangladesh|BGD
NP|尼泊尔|Nepal|NPL
LK|斯里兰卡|Sri Lanka|LKA
MM|缅甸|緬甸|Myanmar|MMR
KH|柬埔寨|金边|Cambodia|KHM
LA|老挝|老撾|Laos|LAO
MN|蒙古|乌兰巴托|Mongolia|MNG
NG|尼日利亚|Nigeria|NGA
KE|肯尼亚|Kenya|KEN
PE|秘鲁|Peru|PER
CO|哥伦比亚|Colombia|COL
CR|哥斯达黎加|Costa Rica|CRI
PA|巴拿马|Panama|PAN
VE|委内瑞拉|Venezuela|VEN
UY|乌拉圭|Uruguay|URY
EC|厄瓜多尔|Ecuador|ECU
RS|塞尔维亚|Serbia|SRB
CY|塞浦路斯|Cyprus|CYP
HR|克罗地亚|Croatia|HRV
LT|立陶宛|Lithuania|LTU
LV|拉脱维亚|Latvia|LVA
EE|爱沙尼亚|Estonia|EST
SK|斯洛伐克|Slovakia|SVK
SI|斯洛文尼亚|Slovenia|SVN
BY|白俄罗斯|白俄羅斯|Belarus|BLR
MD|摩尔多瓦|Moldova|MDA
AL|阿尔巴尼亚|Albania|ALB
GE|格鲁吉亚|Georgia|GEO
AM|亚美尼亚|Armenia|ARM
AZ|阿塞拜疆|Azerbaijan|AZE
IR|伊朗|Iran|IRN
IQ|伊拉克|Iraq|IRQ
QA|卡塔尔|Qatar|QAT
BH|巴林|Bahrain|BHR
JO|约旦|Jordan|JOR
KW|科威特|Kuwait|KWT
OM|阿曼|Oman|OMN
MA|摩洛哥|Morocco|MAR
DZ|阿尔及利亚|Algeria|DZA
TN|突尼斯|Tunisia|TUN
UZ|乌兹别克斯坦|Uzbekistan|UZB
GU|关岛|關島|Guam|GUM
PR|波多黎各|Puerto Rico|PRI
AQ|南极洲|南極洲|Antarctica|ATA
";

        internal static readonly Dictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.Ordinal);
        internal static readonly List<string> Order = new List<string>();
        private static readonly Dictionary<string,string> Aliases = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Regex Words;
        private static readonly Regex Notice = new Regex(@"(?:剩余|流量|到期|过期|订阅|訂閱|续费|套餐|官网|官網|重置|邀请|余额|机场|群组|通知|公告|客服|更新地址|维护中|过期时间|节点失效|流量耗尽|https?://|expire|traffic|quota|remaining)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly HashSet<string> AmbiguousShort = new HashSet<string>(new[]{"in","it","at","is","no","id","am","by","be","do","me","to","so","my","can","us","as","go","per","sin","sea","la","are","for","or","pa","ma","de","ch","mm"});

        static Regions()
        {
            foreach (string line in Data.Split(new [] {'\r','\n'},StringSplitOptions.RemoveEmptyEntries)) {
                string[] a = line.Trim().Split('|');
                Order.Add(a[0]);
                Labels[a[0]]=a[1];
                foreach(string alias in a) Aliases[alias]=a[0];
            }
            var pieces = Aliases.Keys.OrderByDescending(s=>s.Length).Select(s=>
                s[0]<128 ? @"(?<![A-Za-z])" + Regex.Escape(s).Replace(@"\ ",@"[\s\-_]*") + @"(?![A-Za-z])" : Regex.Escape(s));
            Words = new Regex(string.Join("|",pieces), RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        }

        public static string Label(string code)
        {
            string found;
            return code!=null && Labels.TryGetValue(code,out found) ? found : (string.IsNullOrEmpty(code) ? "未识别" : code);
        }

        public static string Detect(string name)
        {
            if(string.IsNullOrWhiteSpace(name) || name.Length > 400 || Notice.IsMatch(name)) return null;
            var hits=new HashSet<string>(StringComparer.Ordinal);
            string t;
            try { t=name.Normalize(NormalizationForm.FormKC); } catch { return null; }
            for(int i=0;i<t.Length-3;i++) {
                if (!char.IsSurrogatePair(t,i) || !char.IsSurrogatePair(t,i+2)) continue;
                int x=char.ConvertToUtf32(t,i)-0x1F1E6, y=char.ConvertToUtf32(t,i+2)-0x1F1E6;
                if(x>=0 && y>=0 && x<26 && y<26) {
                    string flag = new string(new []{(char)('A'+x),(char)('A'+y)});
                    hits.Add(flag);
                    i+=3;
                }
            }
            foreach(Match m in Words.Matches(t)) {
                string key=m.Value;
                if(AmbiguousShort.Contains(key.ToLowerInvariant()) && key!=key.ToUpperInvariant()) {
                    // Lowercase common words in prose are not region evidence.
                    if(m.Index!=0 || key.Length>=t.Length || !char.IsDigit(t[key.Length])) continue;
                }
                string code;
                if(!Aliases.TryGetValue(key,out code)) {
                    string compact=Regex.Replace(key,@"[\s\-_]+","");
                    var entry = Aliases.FirstOrDefault(k=>string.Equals(k.Key.Replace(" ",""),compact,StringComparison.OrdinalIgnoreCase));
                    code = entry.Value;
                }
                if(code!=null) hits.Add(code);
            }
            if(hits.Count!=1) return null;
            string hit=hits.First();
            return Labels.ContainsKey(hit) ? hit : null;
        }
    }

    internal class Node
    {
        public string Name {get;set;}
        public string Code {get;set;}
        public string Type {get;set;}
        public string Id {get;set;}
        public YamlDotNet.RepresentationModel.YamlMappingNode Entry;
    }

    internal class Snapshot
    {
        public string Now;
        public string Mode;
        public string Signature {get;set;}
        public bool CanReject {get{return true;}}
        public int Unclassified;
        public Dictionary<string,Node> Nodes = new Dictionary<string,Node>(StringComparer.Ordinal);
        public HashSet<string> Members = new HashSet<string>(StringComparer.Ordinal);
        public Node Current {get {Node node;return Now!=null && Nodes.TryGetValue(Now,out node)?node:null;}}
        public IEnumerable<Node> Eligible(ISet<string> allowed) {
            return Nodes.Values.Where(n=>n.Code!=null && allowed.Contains(n.Code));
        }
        public bool Contains(string name,ISet<string> allowed) {
            Node node;
            return name!=null && Nodes.TryGetValue(name,out node) && node.Code!=null && allowed.Contains(node.Code);
        }
    }

    internal class Measurement
    {
        public Node Node;
        public int Delay;
        public string Exit;
        public string Note;
        public bool Accepted;
        public bool Finished;
        public string Detail;
    }

    internal static class Choice
    {
        internal const string Deny = "REJECT";
        public static string Best(Snapshot live, ISet<string> allowed, IEnumerable<Measurement> results,
                                  bool verify, int tolerance, string preferred)
        {
            var ok = results.Where(x=>x.Finished && x.Accepted && x.Delay>0 &&
                live.Contains(x.Node.Name,allowed) && live.Nodes[x.Node.Name].Code==x.Node.Code &&
                (!verify || x.Exit==x.Node.Code)).OrderBy(x=>x.Delay).ThenBy(x=>x.Node.Name,StringComparer.Ordinal).ToList();
            if(ok.Count==0) return Deny;
            var old=ok.FirstOrDefault(x=>x.Node.Name==preferred);
            return old!=null && old.Delay<=ok[0].Delay+tolerance ? old.Node.Name : ok[0].Node.Name;
        }
    }
}
