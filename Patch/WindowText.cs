using System;
using System.Collections.Generic;

namespace CommunityPatch
{
    // Embedded in the signed early patch. The SDK's external mod tables are
    // registered only after Steam discovery has finished.
    internal sealed class WindowText
    {
        internal readonly string Title, Step, Complete, Failed, Ready, Search, Workshop, Activation, Warning, Slow, Error, Checking, Loading, Checked, Loaded, Queued, Continue;
        internal readonly string Disabled, Close, Subscriptions, LoadedMods;
        readonly string language;
        internal readonly DependencyText Dependencies;

        WindowText(string code, string row)
        {
            language = code;
            Dependencies = new DependencyText(code);
            var fields = row.Split('|');
            if (fields.Length != 21 || Array.Exists(fields,string.IsNullOrWhiteSpace))
                throw new FormatException("Incomplete loading window translation " + code);
            Title = fields[0];
            Step = fields[1];
            Complete = fields[2];
            Failed = fields[3];
            Ready = fields[4];
            Search = fields[5];
            Workshop = fields[6];
            Activation = fields[7];
            Warning = fields[8];
            Slow = fields[9];
            Error = fields[10];
            Checking = fields[11];
            Loading = fields[12];
            Checked = fields[13];
            Loaded = fields[14];
            Queued = fields[15];
            Continue = fields[16];
            Disabled = fields[17];
            Close = fields[18];
            Subscriptions = fields[19];
            LoadedMods = fields[20];
        }

        internal string Percent(int value)
        {
            if (language=="tr") return "%" + value;
            return value + (language=="fr" || language=="cs" || language=="fi" || language=="es" ||
                language=="de" || language=="ru" || language=="uk" || language=="lt" ? " %" : "%");
        }

        internal static WindowText For(string locale)
        {
            var code = (locale ?? "").Replace('_','-').ToLowerInvariant();
            if (code=="zh-hant" || code=="zh-hk") code="zh-tw";
            if (code=="zh" || code=="zh-hans") code="zh-cn";
            if (All.TryGetValue(code,out var exact)) return exact;
            int separator = code.IndexOf('-');
            return separator>0 && All.TryGetValue(code.Substring(0,separator),out var regional)
                ? regional : All["en"];
        }

        internal static readonly Dictionary<string,WindowText> All = new Dictionary<string,WindowText>
        {
            ["en"] = new WindowText("en",
                "LOADING MODS|STEP|COMPLETE|FAILED|Mods loaded|Looking for mods…|Checking Steam Workshop|Activating mods|" +
                "Continuing without these mods may damage your save.|Check Steam connectivity and pending downloads.|" +
                "Failed|Checking…|Loading…|Checked|Loaded|Queued|Continue anyway|" +
                "Disabled|Close|View subscriptions|View loaded mods"),
            ["fr"] = new WindowText("fr",
                "CHARGEMENT DES MODS|ÉTAPE|TERMINÉ|ÉCHEC|Mods chargés|Recherche des mods…|Vérification du Workshop|Activation des mods|" +
                "Continuer sans ces mods peut endommager ta sauvegarde.|Vérifie ta connexion à Steam et les téléchargements en cours.|" +
                "Échec|Vérification…|Chargement…|Vérifié|Chargé|En attente|Continuer malgré tout|" +
                "Désactivé|Fermer|Voir les abonnements|Voir les mods chargés"),
            ["de"] = new WindowText("de",
                "MODS LADEN|SCHRITT|FERTIG|FEHLER|Mods geladen|Suche nach Mods…|Steam Workshop prüfen|Mods aktivieren|" +
                "Ohne diese Mods kann dein Spielstand beschädigt werden.|Prüfe die Steam-Verbindung und laufende Downloads.|" +
                "Fehler|Prüfung…|Lädt…|Geprüft|Geladen|Wartet|Trotzdem fortfahren|" +
                "Deaktiviert|Schließen|Abonnements anzeigen|Geladene Mods anzeigen"),
            ["zh-cn"] = new WindowText("zh-cn",
                "加载模组|步骤|已完成|失败|模组已加载|正在查找模组…|正在检查创意工坊|正在启用模组|" +
                "缺少这些模组时继续游戏可能会损坏存档。|请检查 Steam 连接和下载进度。|" +
                "失败|检查中…|加载中…|已检查|已加载|等待中|仍要继续|" +
                "已禁用|关闭|查看订阅|查看已加载的模组"),
            ["zh-tw"] = new WindowText("zh-tw",
                "載入模組|步驟|已完成|失敗|模組已載入|正在尋找模組…|正在檢查工作坊|正在啟用模組|" +
                "缺少這些模組時繼續遊戲可能會損壞存檔。|請檢查 Steam 連線與下載進度。|" +
                "失敗|檢查中…|載入中…|已檢查|已載入|等候中|仍要繼續|" +
                "已停用|關閉|查看訂閱|查看已載入的模組"),
            ["cs"] = new WindowText("cs",
                "NAČÍTÁNÍ MODŮ|KROK|HOTOVO|CHYBA|Mody načteny|Vyhledávání modů…|Kontrola Steam Workshopu|Aktivace modů|" +
                "Pokračování bez těchto modů může poškodit uloženou hru.|Zkontroluj připojení ke Steamu a probíhající stahování.|" +
                "Chyba|Kontrola…|Načítání…|Ověřeno|Načteno|Čeká|Přesto pokračovat|" +
                "Vypnuto|Zavřít|Zobrazit odběry|Načtené mody"),
            ["da"] = new WindowText("da",
                "INDLÆSER MODS|TRIN|FÆRDIG|FEJL|Mods indlæst|Søger efter mods…|Tjekker Steam Workshop|Aktiverer mods|" +
                "Hvis du fortsætter uden disse mods, kan dit gemte spil tage skade.|Tjek forbindelsen til Steam og igangværende downloads.|" +
                "Fejl|Tjekker…|Indlæser…|Tjekket|Indlæst|Venter|Fortsæt alligevel|" +
                "Deaktiveret|Luk|Vis abonnementer|Vis indlæste mods"),
            ["nl"] = new WindowText("nl",
                "MODS LADEN|STAP|KLAAR|MISLUKT|Mods geladen|Zoeken naar mods…|Steam Workshop controleren|Mods activeren|" +
                "Doorgaan zonder deze mods kan je opgeslagen spel beschadigen.|Controleer je Steam-verbinding en lopende downloads.|" +
                "Mislukt|Controleren…|Laden…|Gecontroleerd|Geladen|In wachtrij|Toch doorgaan|" +
                "Uitgeschakeld|Sluiten|Abonnementen bekijken|Geladen mods bekijken"),
            ["fi"] = new WindowText("fi",
                "LADATAAN MODEJA|VAIHE|VALMIS|VIRHE|Modit ladattu|Etsitään modeja…|Tarkistetaan Steam Workshop|Aktivoidaan modeja|" +
                "Jatkaminen ilman näitä modeja voi vahingoittaa tallennustasi.|Tarkista Steam-yhteys ja keskeneräiset lataukset.|" +
                "Virhe|Tarkistetaan…|Ladataan…|Tarkistettu|Ladattu|Odottaa|Jatka silti|" +
                "Ei käytössä|Sulje|Näytä tilaukset|Näytä ladatut modit"),
            ["el"] = new WindowText("el",
                "ΦΟΡΤΩΣΗ MOD|ΒΗΜΑ|ΕΤΟΙΜΟ|ΣΦΑΛΜΑ|Τα mod φορτώθηκαν|Αναζήτηση mod…|Έλεγχος Steam Workshop|Ενεργοποίηση mod|" +
                "Αν συνεχίσεις χωρίς αυτά τα mod, ίσως καταστραφεί η αποθήκευσή σου.|Έλεγξε τη σύνδεση στο Steam και τις λήψεις σε εξέλιξη.|" +
                "Σφάλμα|Έλεγχος…|Φόρτωση…|Ελέγχθηκε|Φορτώθηκε|Σε αναμονή|Συνέχεια ούτως ή άλλως|" +
                "Ανενεργό|Κλείσιμο|Προβολή συνδρομών|Φορτωμένα mod"),
            ["hu"] = new WindowText("hu",
                "MODOK BETÖLTÉSE|LÉPÉS|KÉSZ|HIBA|Modok betöltve|Modok keresése…|Steam Műhely ellenőrzése|Modok aktiválása|" +
                "Ezen modok nélkül sérülhet a mentésed, ha folytatod.|Ellenőrizd a Steam-kapcsolatot és a letöltéseket.|" +
                "Hiba|Ellenőrzés…|Betöltés…|Ellenőrizve|Betöltve|Várakozik|Folytatás így is|" +
                "Kikapcsolva|Bezárás|Feliratkozások|Betöltött modok"),
            ["it"] = new WindowText("it",
                "CARICAMENTO MOD|FASE|FATTO|ERRORE|Mod caricate|Ricerca delle mod…|Verifica di Steam Workshop|Attivazione delle mod|" +
                "Continuare senza queste mod può danneggiare il salvataggio.|Verifica la connessione a Steam e i download in corso.|" +
                "Errore|Verifica…|Caricamento…|Verificata|Caricata|In attesa|Continua comunque|" +
                "Disattivata|Chiudi|Vedi sottoscrizioni|Vedi mod caricate"),
            ["ja"] = new WindowText("ja",
                "MOD の読み込み|ステップ|完了|エラー|MOD の読み込み完了|MOD を検索中…|ワークショップを確認中|MOD を有効化中|" +
                "これらの MOD なしで続けると、セーブデータが破損するおそれがあります。|Steam の接続とダウンロード状況を確認してください。|" +
                "失敗|確認中…|読み込み中…|確認済み|読込済み|待機中|このまま続ける|" +
                "無効|閉じる|登録中の MOD を表示|読み込んだ MOD を表示"),
            ["ko"] = new WindowText("ko",
                "모드 불러오기|단계|완료|실패|모드를 불러왔습니다|모드 검색 중…|Steam 창작마당 확인 중|모드 활성화 중|" +
                "이 모드 없이 계속하면 저장 데이터가 손상될 수 있습니다.|Steam 연결 및 다운로드 상태를 확인하세요.|" +
                "실패|확인 중…|불러오는 중…|확인 완료|불러옴|대기 중|그래도 계속하기|" +
                "비활성화|닫기|구독 목록 보기|불러온 모드 보기"),
            ["lt"] = new WindowText("lt",
                "MODIFIKACIJŲ ĮKĖLIMAS|ETAPAS|BAIGTA|KLAIDA|Modifikacijos įkeltos|Ieškoma modifikacijų…|Tikrinamos „Steam“ dirbtuvės|Aktyvinamos modifikacijos|" +
                "Tęsiant be šių modifikacijų gali būti sugadintas išsaugotas žaidimas.|Patikrink ryšį su „Steam“ ir vykstančius atsisiuntimus.|" +
                "Klaida|Tikrinama…|Įkeliama…|Patikrinta|Įkelta|Laukiama|Vis tiek tęsti|" +
                "Išjungta|Uždaryti|Rodyti prenumeratas|Įkeltos modifikacijos"),
            ["pl"] = new WindowText("pl",
                "WCZYTYWANIE MODÓW|ETAP|GOTOWE|BŁĄD|Mody wczytane|Wyszukiwanie modów…|Sprawdzanie Warsztatu Steam|Aktywowanie modów|" +
                "Kontynuowanie bez tych modów może uszkodzić zapis gry.|Sprawdź połączenie ze Steam i trwające pobieranie.|" +
                "Błąd|Sprawdzanie…|Wczytywanie…|Sprawdzono|Wczytano|Oczekuje|Kontynuuj mimo to|" +
                "Wyłączony|Zamknij|Pokaż subskrypcje|Pokaż wczytane mody"),
            ["pt"] = new WindowText("pt",
                "CARREGANDO MODS|ETAPA|CONCLUÍDO|FALHA|Mods carregados|Procurando mods…|Verificando a Oficina Steam|Ativando mods|" +
                "Continuar sem estes mods pode danificar o jogo salvo.|Verifique a conexão com o Steam e os downloads em andamento.|" +
                "Falha|Verificando…|Carregando…|Verificado|Carregado|Na fila|Continuar mesmo assim|" +
                "Desativado|Fechar|Ver inscrições|Ver mods carregados"),
            ["ro"] = new WindowText("ro",
                "ÎNCĂRCARE MODURI|ETAPA|GATA|EROARE|Moduri încărcate|Se caută moduri…|Se verifică Steam Workshop|Se activează modurile|" +
                "Continuarea fără aceste moduri poate deteriora salvarea.|Verifică legătura cu Steam și descărcările în curs.|" +
                "Eroare|Se verifică…|Se încarcă…|Verificat|Încărcat|În așteptare|Continuă oricum|" +
                "Dezactivat|Închide|Vezi abonamentele|Vezi modurile încărcate"),
            ["ru"] = new WindowText("ru",
                "ЗАГРУЗКА МОДОВ|ЭТАП|ГОТОВО|ОШИБКА|Моды загружены|Поиск модов…|Проверка Мастерской Steam|Активация модов|" +
                "Если продолжить без этих модов, сохранение может быть повреждено.|Проверьте подключение к Steam и текущие загрузки.|" +
                "Ошибка|Проверка…|Загрузка…|Проверено|Загружено|В очереди|Всё равно продолжить|" +
                "Отключён|Закрыть|Показать подписки|Загруженные моды"),
            ["es"] = new WindowText("es",
                "CARGA DE MODS|PASO|LISTO|ERROR|Mods cargados|Buscando mods…|Comprobando Steam Workshop|Activando mods|" +
                "Continuar sin estos mods puede dañar la partida guardada.|Comprueba la conexión a Steam y las descargas en curso.|" +
                "Error|Comprobando…|Cargando…|Comprobado|Cargado|En espera|Continuar de todos modos|" +
                "Desactivado|Cerrar|Ver suscripciones|Ver mods cargados"),
            ["tr"] = new WindowText("tr",
                "MODLAR YÜKLENİYOR|ADIM|TAMAM|HATA|Modlar yüklendi|Modlar aranıyor…|Steam Atölyesi denetleniyor|Modlar etkinleştiriliyor|" +
                "Bu modlar olmadan devam etmek oyun kaydına zarar verebilir.|Steam bağlantısını ve devam eden indirmeleri kontrol et.|" +
                "Hata|Denetleniyor…|Yükleniyor…|Denetlendi|Yüklendi|Sırada|Yine de devam et|" +
                "Devre dışı|Kapat|Abonelikleri göster|Yüklenen modları göster"),
            ["uk"] = new WindowText("uk",
                "ЗАВАНТАЖЕННЯ МОДІВ|ЕТАП|ГОТОВО|ПОМИЛКА|Моди завантажено|Пошук модів…|Перевірка Майстерні Steam|Активація модів|" +
                "Якщо продовжити без цих модів, збереження може пошкодитися.|Перевірте з’єднання зі Steam та поточні завантаження.|" +
                "Помилка|Перевірка…|Завантаження…|Перевірено|Завантажено|У черзі|Усе одно продовжити|" +
                "Вимкнено|Закрити|Показати підписки|Завантажені моди"),
        };
    }
}
