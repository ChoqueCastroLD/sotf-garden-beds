using UnityEngine.Localization.Settings;

namespace GardenBeds;

static class Lang
{
    public const int StoneTitle = 0, StoneText = 1, SteelTitle = 2, SteelText = 3, Page = 4, Medium = 5, Large = 6;

    static readonly Dictionary<string, string[]> Packs = new()
    {
        ["en"] = new[]
        {
            "Stone Hoe", "A sharp slab of stone lashed to a long stick. Swing it at open grassy ground to till a garden patch. Patches line up with the beds next to them.",
            "Steel Hoe", "A climbing pick taped to a long metal pole, adze forward like a mattock. Every swing at grassy ground tills a row of three garden patches.",
            "Compost bins", "Medium compost bin", "Large compost bin",
        },
        ["es"] = new[]
        {
            "Azada de piedra", "Una lasca de piedra afilada atada a un palo largo. Golpea el suelo con pasto para arar una parcela de huerto. Las parcelas se alinean con las de al lado.",
            "Azada de acero", "Un piolet sujeto con cinta a una barra de metal, con la azuela hacia delante como un zapapico. Cada golpe en suelo con pasto ara una fila de tres parcelas.",
            "Compostadores", "Compostador mediano", "Compostador grande",
        },
        ["de"] = new[]
        {
            "Steinhacke", "Eine scharfe Steinplatte, an einen langen Stock gebunden. Schlag damit auf offenen Grasboden, um ein Gartenbeet anzulegen. Neue Beete richten sich an den Nachbarbeeten aus.",
            "Stahlhacke", "Ein Kletterpickel, mit Klebeband an eine lange Metallstange geklebt, die Dechsel nach vorn wie bei einer Breithacke. Jeder Schlag auf Grasboden legt eine Reihe aus drei Gartenbeeten an.",
            "Komposter", "Mittlerer Komposter", "Großer Komposter",
        },
        ["fr"] = new[]
        {
            "Houe en pierre", "Une lame de pierre tranchante attachée à un long bâton. Frappe un sol herbeux dégagé pour labourer une parcelle de potager. Les parcelles s'alignent sur celles d'à côté.",
            "Houe en acier", "Un piolet scotché à une longue barre de métal, l'herminette vers l'avant comme une pioche. Chaque coup sur un sol herbeux laboure une rangée de trois parcelles.",
            "Composteurs", "Composteur moyen", "Grand composteur",
        },
        ["it"] = new[]
        {
            "Zappa di pietra", "Una lastra di pietra affilata legata a un lungo bastone. Colpisci il terreno erboso libero per zappare un'aiuola dell'orto. Le aiuole si allineano a quelle vicine.",
            "Zappa d'acciaio", "Una piccozza fissata con il nastro a un lungo palo di metallo, con la lama in avanti come un piccone. Ogni colpo sul terreno erboso zappa una fila di tre aiuole.",
            "Compostiere", "Compostiera media", "Compostiera grande",
        },
        ["pt"] = new[]
        {
            "Enxada de pedra", "Uma lasca de pedra afiada amarrada a um galho comprido. Golpeie o chão gramado para arar um canteiro de horta. Os canteiros se alinham com os vizinhos.",
            "Enxada de aço", "Uma picareta de escalada presa com fita a uma barra de metal comprida, com a lâmina para a frente como um enxadão. Cada golpe no chão gramado ara uma fileira de três canteiros.",
            "Composteiras", "Composteira média", "Composteira grande",
        },
        ["ru"] = new[]
        {
            "Каменная мотыга", "Острая каменная пластина, примотанная к длинной палке. Ударьте по открытой траве, чтобы вскопать грядку. Новые грядки выравниваются по соседним.",
            "Стальная мотыга", "Ледоруб, примотанный скотчем к длинному металлическому шесту лезвием вперёд, как кирка-мотыга. Каждый удар по траве вскапывает ряд из трёх грядок.",
            "Компостеры", "Средний компостер", "Большой компостер",
        },
        ["pl"] = new[]
        {
            "Kamienna motyka", "Ostry kawałek kamienia przywiązany do długiego kija. Uderz nim w porośniętą trawą ziemię, aby przekopać grządkę. Grządki ustawiają się w jednej linii z sąsiednimi.",
            "Stalowa motyka", "Czekan przyklejony taśmą do długiego metalowego drążka, ostrzem do przodu jak kilof. Każde uderzenie w trawiastą ziemię przekopuje rząd trzech grządek.",
            "Kompostowniki", "Średni kompostownik", "Duży kompostownik",
        },
        ["ja"] = new[]
        {
            "石のクワ", "長い棒に鋭い石板を縛りつけたもの。草の生えた地面を叩くと畑の区画を耕せる。区画は隣の畑にそろって並ぶ。",
            "鋼のクワ", "長い金属棒にピッケルをテープで固定し、つるはしのように刃を前に向けたもの。草地を一振りするたびに畑の区画を3つ並べて耕す。",
            "コンポスター", "コンポスター（中）", "コンポスター（大）",
        },
        ["ko"] = new[]
        {
            "돌 괭이", "날카로운 돌판을 긴 막대에 묶은 것. 풀이 난 땅을 내리쳐 텃밭 한 칸을 갈 수 있다. 새 칸은 옆 밭에 맞춰 줄을 맞춘다.",
            "강철 괭이", "긴 금속 막대에 피켈을 테이프로 감아 곡괭이처럼 날을 앞으로 향하게 한 것. 풀밭을 한 번 내리칠 때마다 텃밭 세 칸을 한 줄로 간다.",
            "퇴비통", "중형 퇴비통", "대형 퇴비통",
        },
        ["zh"] = new[]
        {
            "石锄", "一块锋利的石片绑在长木棍上。挥向开阔的草地即可开垦一块菜地。新菜地会与旁边的菜地对齐。",
            "钢锄", "一把用胶带固定在长金属杆上的冰镐，镐刃朝前，像鹤嘴锄一样。每次挥向草地都会开垦一排三块菜地。",
            "堆肥箱", "中型堆肥箱", "大型堆肥箱",
        },
        ["zh-Hant"] = new[]
        {
            "石鋤", "一塊鋒利的石片綁在長木棍上。揮向開闊的草地即可開墾一塊菜圃。新菜圃會與旁邊的菜圃對齊。",
            "鋼鋤", "一把用膠帶固定在長金屬桿上的冰斧，斧刃朝前，像鶴嘴鋤一樣。每次揮向草地都會開墾一排三塊菜圃。",
            "堆肥箱", "中型堆肥箱", "大型堆肥箱",
        },
        ["tr"] = new[]
        {
            "Taş Çapa", "Uzun bir sopaya bağlanmış keskin bir taş parçası. Bir bahçe parseli sürmek için açık çimenlik zemine vur. Parseller yanındaki tarhlarla aynı hizaya gelir.",
            "Çelik Çapa", "Uzun bir metal çubuğa bantla tutturulmuş, ağzı kazma gibi öne bakan bir buz kazması. Çimenlik zemine her vuruş üç bahçe parselinden oluşan bir sıra sürer.",
            "Kompost kutuları", "Orta kompost kutusu", "Büyük kompost kutusu",
        },
        ["cs"] = new[]
        {
            "Kamenná motyka", "Ostrý kus kamene přivázaný k dlouhé holi. Udeř do travnaté půdy a vykopeš záhon. Nové záhony se zarovnají se sousedními.",
            "Ocelová motyka", "Cepín přilepený páskou k dlouhé kovové tyči, ostřím dopředu jako krumpáč. Každý úder do travnaté půdy vykope řadu tří záhonů.",
            "Kompostéry", "Střední kompostér", "Velký kompostér",
        },
        ["sv"] = new[]
        {
            "Stenhacka", "En vass stenflisa fastsurrad på en lång pinne. Slå på öppen gräsmark för att gräva upp en odlingsruta. Rutorna linjerar med bäddarna bredvid.",
            "Stålhacka", "En isyxa tejpad på en lång metallstång, med bladet framåt som en hacka. Varje slag på gräsmark gräver upp en rad med tre odlingsrutor.",
            "Kompostlådor", "Mellanstor kompostlåda", "Stor kompostlåda",
        },
        ["fi"] = new[]
        {
            "Kivikuokka", "Terävä kivilaatta sidottuna pitkään keppiin. Lyö sillä avointa nurmimaata kääntääksesi kasvimaapalstan. Palstat asettuvat linjaan viereisten kanssa.",
            "Teräskuokka", "Pitkään metallitankoon teipattu jäähakku, terä eteenpäin kuin kuokassa. Jokainen isku nurmimaahan kääntää kolmen palstan rivin.",
            "Kompostorit", "Keskikokoinen kompostori", "Suuri kompostori",
        },
    };

    public static string[] English => Packs["en"];

    public static string[] Current
    {
        get
        {
            var code = LocalizationSettings.SelectedLocale?.Identifier.Code ?? "en";
            return Packs.TryGetValue(code, out var p) || Packs.TryGetValue(code.Split('-')[0], out p) ? p : English;
        }
    }
}
