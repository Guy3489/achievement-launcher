using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace AchievementLauncher;

internal sealed record InterfaceLocale(string Code, string Name, string Aliases)
{
    internal bool Matches(string query) => query.Length == 0 ||
        Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        Aliases.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        Code.Equals(query, StringComparison.OrdinalIgnoreCase);
}

internal static class InterfaceLocales
{
    // Do not offer a language if the release does not actually contain its dictionary.
    private const string Names = """
ru|Русский|русский
en|English|английский
de|Deutsch|немецкий
uk|Українська|украинский
fr|Français|французский
es|Español (España)|испанский испания
it|Italiano|итальянский
pl|Polski|польский
ja|日本語|японский
zh-CN|简体中文|китайский упрощенный упрощённый
zh-TW|繁體中文|китайский традиционный
pt-PT|Português (Portugal)|португальский португалия
pt-BR|Português (Brasil)|бразильский португальский
es-419|Español (Latinoamérica)|испанский латинская америка
tr|Türkçe|турецкий
ko|한국어|корейский
ar|العربية|арабский
kk|Қазақша|казахский
be|Беларуская|белорусский беларуский
cs|Čeština|чешский
bg|Български|болгарский
da|Dansk|датский
nl|Nederlands|голландский нидерландский
fi|Suomi|финский
el|Ελληνικά|греческий
hu|Magyar|венгерский
id|Bahasa Indonesia|индонезийский
ms|Bahasa Melayu|малайский
no|Norsk|норвежский
ro|Română|румынский
sv|Svenska|шведский
th|ไทย|тайский
vi|Tiếng Việt|вьетнамский
ka|ქართული|грузинский
hy|Հայերեն|армянский
az|Azərbaycan dili|азербайджанский
uz|O‘zbekcha|узбекский
tg|Тоҷикӣ|таджикский
ky|Кыргызча|кыргызский киргизский
tt|Татарча|татарский
sr|Српски|сербский
hr|Hrvatski|хорватский
sk|Slovenčina|словацкий
sl|Slovenščina|словенский
et|Eesti|эстонский
lt|Lietuvių|литовский
lv|Latviešu|латышский
he|עברית|иврит
hi|हिन्दी|хинди
fa|فارسی|персидский фарси
bn|বাংলা|бенгальский
ta|தமிழ்|тамильский
ur|اردو|урду
sw|Kiswahili|суахили
ca|Català|каталанский каталонский
af|Afrikaans|африкаанс
am|አማርኛ|амхарский
sq|Shqip|албанский
eu|Euskara|баскский
bs|Bosanski|боснийский
ceb|Cebuano|себуанский
co|Corsu|корсиканский
cy|Cymraeg|валлийский
eo|Esperanto|эсперанто
fy|Frysk|фризский
ga|Gaeilge|ирландский
gd|Gàidhlig|шотландский гэльский
gl|Galego|галисийский
gu|ગુજરાતી|гуджарати
ha|Hausa|хауса
haw|ʻŌlelo Hawaiʻi|гавайский
ht|Kreyòl ayisyen|гаитянский
ig|Igbo|игбо
is|Íslenska|исландский
jv|Basa Jawa|яванский
km|ខ្មែរ|кхмерский
kn|ಕನ್ನಡ|каннада
ku|Kurdî|курдский курманджи
la|Latina|латинский латынь
lb|Lëtzebuergesch|люксембургский
lo|ລາວ|лаосский
mg|Malagasy|малагасийский
mi|Te reo Māori|маори
mk|Македонски|македонский
ml|മലയാളം|малаялам
mn|Монгол|монгольский
mr|मराठी|маратхи
mt|Malti|мальтийский
my|မြန်မာ|бирманский
ne|नेपाली|непальский
ny|Chichewa|ньянджа чичева
or|ଓଡ଼ିଆ|ория одиа
pa|ਪੰਜਾਬੀ|панджаби пенджабский
ps|پښتو|пушту
sd|سنڌي|синдхи
si|සිංහල|сингальский
sm|Gagana Sāmoa|самоанский
sn|Shona|шона
so|Soomaali|сомалийский
st|Sesotho|сесото
su|Basa Sunda|сунданский
te|తెలుగు|телугу
tl|Filipino|филиппинский тагальский
xh|IsiXhosa|коса
yi|ייִדיש|идиш
yo|Yorùbá|йоруба
zu|IsiZulu|зулу
as|অসমীয়া|ассамский
ay|Aymara|аймара
bm|Bamanankan|бамбара
bho|भोजपुरी|бходжпури
ckb|کوردیی ناوەندی|центральнокурдский сорани
dv|ދިވެހި|дивехи мальдивский
doi|डोगरी|догри
ee|Eʋegbe|эве
gn|Avañe’ẽ|гуарани
hmn|Hmoob|хмонг
ilo|Ilokano|илоканский
kri|Krio|крио
lg|Luganda|луганда
ln|Lingála|лингала
lus|Mizo ṭawng|мизо
mai|मैथिली|майтхили
mni-Mtei|ꯃꯤꯇꯩ ꯂꯣꯟ|манипури мейтей
nso|Sepedi|северный сото
om|Afaan Oromoo|оромо
qu|Runasimi|кечуа
sa|संस्कृतम्|санскрит
tk|Türkmençe|туркменский
ts|Xitsonga|тсонга
ug|ئۇيغۇرچە|уйгурский
ak|Akan|акан тви
gom|कोंकणी|конкани
rw|Kinyarwanda|киньяруанда
zh-HK|繁體中文（香港）|китайский гонконг
""";

    internal static readonly InterfaceLocale[] Available = Build();
    internal static InterfaceLocale? Find(string? code) =>
        Available.FirstOrDefault(l => l.Code.Equals(code, StringComparison.OrdinalIgnoreCase));

    private static InterfaceLocale[] Build()
    {
        var resources = typeof(InterfaceLocales).Assembly.GetManifestResourceNames().ToHashSet();
        var rows = new List<InterfaceLocale>();
        foreach (var line in Names.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = line.Split('|');
            string code = fields[0];
            if (code is not ("ru" or "en") && !resources.Contains("LauncherLanguages." + code + ".json")) continue;
            string aliases = fields[2];
            try { aliases += " " + CultureInfo.GetCultureInfo(code).EnglishName; }
            catch (CultureNotFoundException) { }
            rows.Add(new(code, fields[1], aliases));
        }
        return rows.Take(2).Concat(rows.Skip(2).OrderBy(l => l.Name,StringComparer.InvariantCultureIgnoreCase)).ToArray();
    }
}

public partial class MainWindow
{
    private void PopulateInterfaceLanguages()
    {
        foreach (var language in InterfaceLocales.Available)
        {
            InterfaceLanguage.Items.Add(new ComboBoxItem {
                Content = language.Name, Tag = language.Code, DataContext = language,
                ToolTip = language.Name + " · " + language.Code
            });
        }
    }

    private void LanguageDropdownOpened(object sender, EventArgs e)
    {
        if (InterfaceLanguage.Template.FindName("LanguageQuery", InterfaceLanguage) is not TextBox search) return;
        search.Clear();
        FilterLanguages("");
        Dispatcher.BeginInvoke(() =>
        {
            if (!InterfaceLanguage.IsDropDownOpen) return;
            search.Focus();
            if (InterfaceLanguage.SelectedItem is ComboBoxItem current) current.BringIntoView();
        }, DispatcherPriority.Input);
    }

    internal int FilterLanguages(string text)
    {
        text = text.Trim();
        int count = 0;
        foreach (ComboBoxItem item in InterfaceLanguage.Items)
        {
            bool visible = item.DataContext is InterfaceLocale locale && locale.Matches(text);
            item.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (visible) count++;
        }
        if (InterfaceLanguage.Template?.FindName("EmptyLanguages", InterfaceLanguage) is TextBlock empty)
            empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        return count;
    }

    private void LanguageQueryChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox input || InterfaceLanguage?.IsDropDownOpen != true) return;
        FilterLanguages(input.Text);
        if (InterfaceLanguage.Template.FindName("LanguageScroll", InterfaceLanguage) is ScrollViewer scroll)
            scroll.ScrollToTop();
    }

    private void LanguageQueryKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Down or Key.Escape)) return;
        e.Handled = true;
        if (e.Key == Key.Escape) { InterfaceLanguage.IsDropDownOpen = false; return; }
        var visible = InterfaceLanguage.Items.Cast<ComboBoxItem>().Where(i => i.Visibility == Visibility.Visible);
        var query = ((TextBox)sender).Text.Trim();
        var first = visible.FirstOrDefault(i => string.Equals((string)i.Tag,query,StringComparison.OrdinalIgnoreCase))
            ?? visible.FirstOrDefault();
        if (first == null) return;
        if (e.Key == Key.Down) { first.Focus(); return; }
        InterfaceLanguage.SelectedItem = first;
        InterfaceLanguage.IsDropDownOpen = false;
        InterfaceLanguage.Focus();
    }

    private void LanguageDropdownClosed(object sender, EventArgs e) => FilterLanguages("");
}
