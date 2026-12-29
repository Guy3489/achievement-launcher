import json,urllib.parse,urllib.request,urllib.error,time,pathlib,re,unicodedata
codes = 'de uk fr es it pl ja zh-CN zh-TW pt-PT pt-BR es-419 tr ko ar kk be cs bg da nl fi el hu id ms no ro sv th vi ka hy az uz tg ky tt sr hr sk sl et lt lv he hi fa bn ta ur sw ca af am sq eu bs ceb co cy eo fy ga gd gl gu ha haw ht ig is jv km kn ku la lb lo mg mi mk ml mn mr mt my ne ny or pa ps sd si sm sn so st su te tl xh yi yo zu as ay bm bho ckb dv doi ee gn hmn ilo kri lg ln lus mai mni-Mtei nso om qu sa tk ts ug ak gom rw zh-HK'.split()
labels=json.load(open('catalog-input.json',encoding='utf-8'))
out=pathlib.Path('AchievementLauncher/Languages')
out.mkdir(exist_ok=True)
glossary = """All|Installed|Demos|Other|Settings|Appearance|Library|Interface language|Achievements|Guide|Game info|Trailer|Connect|Launch game|Reset all|Save to Steam|Unlock all|Search languages|Done
de|Alle|Installiert|Demos|Weitere|Einstellungen|Darstellung|Bibliothek|Sprache der Oberfläche|Errungenschaften|Anleitung|Spielinfos|Trailer|Verbinden|Spiel starten|Alle zurücksetzen|In Steam speichern|Alle freischalten|Sprache suchen|Fertig
uk|Усі|Встановлені|Демо|Інші|Налаштування|Вигляд|Бібліотека|Мова інтерфейсу|Досягнення|Посібник|Про гру|Трейлер|Підключитися|Запустити гру|Скинути всі|Зберегти у Steam|Відкрити всі|Знайти мову|Готово
be|Усе|Усталяваныя|Дэма|Іншыя|Налады|Выгляд|Бібліятэка|Мова інтэрфейсу|Дасягненні|Дапаможнік|Пра гульню|Трэйлер|Падлучыцца|Запусціць гульню|Скінуць усе|Захаваць у Steam|Адкрыць усе|Знайсці мову|Гатова
kk|Барлығы|Орнатылған|Демо|Басқа|Баптаулар|Көрініс|Кітапхана|Интерфейс тілі|Жетістіктер|Нұсқаулық|Ойын туралы|Трейлер|Қосылу|Ойынды бастау|Бәрін қалпына келтіру|Steam-ге сақтау|Барлығын ашу|Тілді іздеу|Дайын
fr|Tous|Installés|Démos|Autres|Paramètres|Apparence|Bibliothèque|Langue de l’interface|Succès|Guide|Infos du jeu|Bande-annonce|Connexion|Lancer le jeu|Tout réinitialiser|Enregistrer sur Steam|Tout débloquer|Rechercher une langue|Terminé
es|Todos|Instalados|Demos|Otros|Ajustes|Apariencia|Biblioteca|Idioma de la interfaz|Logros|Guía|Información|Tráiler|Conectar|Iniciar juego|Restablecer todo|Guardar en Steam|Desbloquear todo|Buscar idioma|Listo
es-419|Todos|Instalados|Demos|Otros|Configuración|Apariencia|Biblioteca|Idioma de la interfaz|Logros|Guía|Acerca del juego|Tráiler|Conectar|Iniciar juego|Restablecer todo|Guardar en Steam|Desbloquear todo|Buscar idioma|Listo
it|Tutti|Installati|Demo|Altri|Impostazioni|Aspetto|Libreria|Lingua dell’interfaccia|Achievement|Guida|Info gioco|Trailer|Connetti|Avvia gioco|Reimposta tutto|Salva su Steam|Sblocca tutto|Cerca lingua|Fine
pt-PT|Todos|Instalados|Demos|Outros|Definições|Aspeto|Biblioteca|Idioma da interface|Proezas|Guia|Sobre o jogo|Trailer|Ligar|Iniciar jogo|Repor tudo|Guardar no Steam|Desbloquear tudo|Procurar idioma|Concluído
pt-BR|Todos|Instalados|Demos|Outros|Configurações|Aparência|Biblioteca|Idioma da interface|Conquistas|Guia|Sobre o jogo|Trailer|Conectar|Iniciar jogo|Redefinir tudo|Salvar no Steam|Desbloquear tudo|Buscar idioma|Concluído
pl|Wszystkie|Zainstalowane|Dema|Inne|Ustawienia|Wygląd|Biblioteka|Język interfejsu|Osiągnięcia|Poradnik|O grze|Zwiastun|Połącz|Uruchom grę|Zresetuj wszystkie|Zapisz na Steam|Odblokuj wszystkie|Znajdź język|Gotowe
tr|Tümü|Yüklü|Demolar|Diğer|Ayarlar|Görünüm|Kütüphane|Arayüz dili|Başarımlar|Rehber|Oyun bilgisi|Fragman|Bağlan|Oyunu başlat|Tümünü sıfırla|Steam'e kaydet|Tümünü aç|Dil ara|Tamam
ja|すべて|インストール済み|体験版|その他|設定|外観|ライブラリ|表示言語|実績|ガイド|ゲーム情報|トレーラー|接続|ゲームを起動|すべてリセット|Steam に保存|すべて解除|言語を検索|完了
zh-CN|全部|已安装|试玩版|其他|设置|外观|库|界面语言|成就|指南|游戏信息|预告片|连接|启动游戏|全部重置|保存到 Steam|全部解锁|搜索语言|完成
zh-TW|全部|已安裝|試玩版|其他|設定|外觀|收藏庫|介面語言|成就|指南|遊戲資訊|預告片|連線|啟動遊戲|全部重設|儲存至 Steam|全部解鎖|搜尋語言|完成
ko|전체|설치됨|체험판|기타|설정|화면 설정|라이브러리|인터페이스 언어|도전 과제|가이드|게임 정보|트레일러|연결|게임 실행|모두 초기화|Steam에 저장|모두 잠금 해제|언어 검색|완료
ar|الكل|المثبّتة|تجريبية|أخرى|الإعدادات|المظهر|المكتبة|لغة الواجهة|الإنجازات|دليل|معلومات اللعبة|العرض الترويجي|اتصال|تشغيل اللعبة|إعادة ضبط الكل|حفظ في Steam|فتح الكل|البحث عن لغة|تم
bg|Всички|Инсталирани|Демо|Други|Настройки|Изглед|Библиотека|Език на интерфейса|Постижения|Ръководство|За играта|Трейлър|Свързване|Стартиране|Нулирай всички|Запази в Steam|Отключи всички|Търсене на език|Готово
cs|Vše|Nainstalované|Dema|Ostatní|Nastavení|Vzhled|Knihovna|Jazyk rozhraní|Úspěchy|Návod|O hře|Upoutávka|Připojit|Spustit hru|Obnovit vše|Uložit na Steam|Odemknout vše|Vyhledat jazyk|Hotovo
da|Alle|Installeret|Demoer|Andre|Indstillinger|Udseende|Bibliotek|Grænsefladesprog|Præstationer|Guide|Spilinfo|Trailer|Tilslut|Start spil|Nulstil alle|Gem på Steam|Lås alle op|Søg efter sprog|Færdig
nl|Alle|Geïnstalleerd|Demo’s|Overige|Instellingen|Weergave|Bibliotheek|Interfacetaal|Prestaties|Gids|Spelinfo|Trailer|Verbinden|Spel starten|Alles resetten|Opslaan op Steam|Alles ontgrendelen|Taal zoeken|Klaar
fi|Kaikki|Asennetut|Demot|Muut|Asetukset|Ulkoasu|Kirjasto|Käyttöliittymän kieli|Saavutukset|Opas|Pelin tiedot|Traileri|Yhdistä|Käynnistä peli|Nollaa kaikki|Tallenna Steamiin|Avaa kaikki|Etsi kieli|Valmis
el|Όλα|Εγκατεστημένα|Demo|Άλλα|Ρυθμίσεις|Εμφάνιση|Βιβλιοθήκη|Γλώσσα εφαρμογής|Επιτεύγματα|Οδηγός|Πληροφορίες|Τρέιλερ|Σύνδεση|Εκκίνηση παιχνιδιού|Επαναφορά όλων|Αποθήκευση στο Steam|Ξεκλείδωμα όλων|Αναζήτηση γλώσσας|Τέλος
hu|Összes|Telepítve|Demók|Egyéb|Beállítások|Megjelenés|Könyvtár|Felület nyelve|Teljesítmények|Útmutató|Játékinfó|Előzetes|Csatlakozás|Játék indítása|Mind visszaállítása|Mentés a Steamre|Mind feloldása|Nyelv keresése|Kész
id|Semua|Terpasang|Demo|Lainnya|Pengaturan|Tampilan|Koleksi|Bahasa antarmuka|Pencapaian|Panduan|Info game|Trailer|Hubungkan|Mulai game|Atur ulang semua|Simpan ke Steam|Buka semua|Cari bahasa|Selesai
ms|Semua|Dipasang|Demo|Lain-lain|Tetapan|Paparan|Pustaka|Bahasa antara muka|Pencapaian|Panduan|Info permainan|Treler|Sambung|Mula permainan|Tetapkan semula semua|Simpan ke Steam|Buka semua|Cari bahasa|Selesai
no|Alle|Installert|Demoer|Andre|Innstillinger|Utseende|Bibliotek|Grensesnittspråk|Prestasjoner|Veiledning|Spillinfo|Trailer|Koble til|Start spill|Tilbakestill alle|Lagre på Steam|Lås opp alle|Søk etter språk|Ferdig
ro|Toate|Instalate|Demo|Altele|Setări|Aspect|Bibliotecă|Limba interfeței|Realizări|Ghid|Despre joc|Trailer|Conectare|Pornește jocul|Resetează tot|Salvează pe Steam|Deblochează tot|Caută limba|Gata
sv|Alla|Installerade|Demor|Övriga|Inställningar|Utseende|Bibliotek|Gränssnittsspråk|Prestationer|Guide|Spelinfo|Trailer|Anslut|Starta spel|Återställ alla|Spara på Steam|Lås upp alla|Sök språk|Klar
th|ทั้งหมด|ติดตั้งแล้ว|เดโม|อื่น ๆ|การตั้งค่า|รูปลักษณ์|คลัง|ภาษาอินเทอร์เฟซ|ความสำเร็จ|คู่มือ|ข้อมูลเกม|ตัวอย่างเกม|เชื่อมต่อ|เริ่มเกม|รีเซ็ตทั้งหมด|บันทึกไปยัง Steam|ปลดล็อกทั้งหมด|ค้นหาภาษา|เสร็จสิ้น
vi|Tất cả|Đã cài đặt|Demo|Khác|Cài đặt|Giao diện|Thư viện|Ngôn ngữ giao diện|Thành tựu|Hướng dẫn|Thông tin game|Trailer|Kết nối|Khởi chạy|Đặt lại tất cả|Lưu vào Steam|Mở khóa tất cả|Tìm ngôn ngữ|Xong""".splitlines()
keys=glossary[0].split('|')
overrides={}
for line in glossary[1:]:
    code,*terms=line.split('|')
    overrides[code]=dict(zip(keys,terms,strict=True))
overrides['zh-HK']=overrides['zh-TW']
def normalize(x):
    return ''.join(str(unicodedata.decimal(c)) if c.isdecimal() else c for c in x)
def clean(k,v):
    v=v.strip().replace('｛','{').replace('｝','}')
    v=re.sub(r'\{\s*(\d)\s*\}',lambda m:'{'+normalize(m[1])+'}',v)
    if not v or len(v)>max(128,5*len(k)) or sorted(re.findall(r'\{\d\}',k))!=sorted(re.findall(r'\{\d\}',v)) or re.search(r'\d{3}\s*[|｜]',v): return None
    if '\n' in k and '\n' not in v: v=re.sub(r'(\{1\})\s*',r'\1\n',v)
    return v
def translate(keys,lang):
    text = '\n'.join(k.replace('\n',' ') for k in keys)
    url = 'https://translate.googleapis.com/translate_a/single?'+urllib.parse.urlencode(dict(client='gtx',sl='en',tl=lang,dt='t',q=text))
    with urllib.request.urlopen(url,timeout=12) as r:
        raw = ''.join(x[0] for x in json.load(r)[0] if x[0]).splitlines()
    if len(raw)!=len(keys): return {}
    return {k:clean(k,v) for k,v in zip(keys,raw)}
stop=False
for lang in codes:
    path=out/(lang+'.json')
    vals=json.loads(path.read_text(encoding="utf-8")) if path.is_file() else {}
    vals.update(overrides.get(lang,{}))
    vals.update({"Google":"Google","DLC":"DLC","VK Video":"VK Video","Achievement Launcher on GitHub • Guy3489":"Achievement Launcher · GitHub · Guy3489"})
    for k in list(vals):
        if k not in labels or not clean(k,vals[k]): del vals[k]
        else: vals[k]=clean(k,vals[k])
    missing = [k for k in labels if k not in vals]
    chunks=[]
    for k in missing:
        if not chunks or len(urllib.parse.quote_plus('\n'.join(chunks[-1]+[k])))>6300 or len('\n'.join(chunks[-1]+[k]))>4200:
            chunks.append([])
        chunks[-1].append(k)
    for chunk in chunks:
        if stop: break
        try:
            vals.update({k:v for k,v in translate(chunk,lang).items() if v})
        except urllib.error.HTTPError as ex:
            print('HTTP',lang,ex.code,flush=True)
            stop=ex.code in (403,429)
            break
        except Exception as ex:
            print('Unavailable',lang,type(ex).__name__,flush=True)
            break
        finally: time.sleep(0.55)
    print('PACK',lang,len(vals),[vals.get(k,'') for k in ('Settings','Achievements','Interface language','My route')],flush=True)
    if len(vals)>=len(labels)*.90:
        with path.open('w',encoding='utf-8') as f: json.dump({k:vals[k] for k in labels if k in vals},f,ensure_ascii=False,indent=2)
