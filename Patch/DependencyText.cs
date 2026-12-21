using System;
using System.Collections.Generic;

namespace CommunityPatch
{
    internal sealed class DependencyText
    {
        internal readonly string Heading, RequiredBy, Subscribe, Download, Downloading, Enable, Restart, Retry, Unavailable, Incomplete, EnableAll, ViewOnSteam, Reload, Enabled;

        internal DependencyText(string code)
        {
            var fields = Translations[code].Split('|');
            if (fields.Length != 14 || !fields[1].Contains("{0}") || !fields[10].Contains("{0}") ||
                Array.Exists(fields,string.IsNullOrWhiteSpace))
                throw new FormatException("Incomplete dependency translation " + code);
            Heading = fields[0];
            RequiredBy = fields[1];
            Subscribe = fields[2];
            Download = fields[3];
            Downloading = fields[4];
            Enable = fields[5];
            Restart = fields[6];
            Retry = fields[7];
            Unavailable = fields[8];
            Incomplete = fields[9];
            EnableAll = fields[10];
            ViewOnSteam = fields[11];
            Reload = fields[12];
            Enabled = fields[13];
        }

        static readonly Dictionary<string,string> Translations = new Dictionary<string,string>
        {
            ["en"] = "Mod dependencies|Required by {0}|Subscribe & enable|Download & enable|Downloading…|Enable|Restart game|Retry|Unavailable|Some requirements could not be checked.|Enable all dependencies ({0})|View on Steam|Reload mods|Enabled",
            ["fr"] = "Dépendances des mods|Requis par {0}|S’abonner et activer|Télécharger et activer|Téléchargement…|Activer|Relancer le jeu|Réessayer|Indisponible|Certaines dépendances n’ont pas pu être vérifiées.|Activer les dépendances ({0})|Voir sur Steam|Recharger les mods|Activée",
            ["de"] = "Mod-Abhängigkeiten|Benötigt von {0}|Abonnieren & aktivieren|Laden & aktivieren|Wird geladen…|Aktivieren|Spiel neu starten|Erneut versuchen|Nicht verfügbar|Einige Abhängigkeiten konnten nicht geprüft werden.|Alle Abhängigkeiten aktivieren ({0})|Auf Steam ansehen|Mods neu laden|Aktiviert",
            ["zh-cn"] = "模组依赖项|{0} 需要此模组|订阅并启用|下载并启用|正在下载…|启用|重启游戏|重试|不可用|无法检查部分依赖项。|启用所有依赖项（{0}）|在 Steam 上查看|重新加载模组|已启用",
            ["zh-tw"] = "模組相依項目|{0} 需要此模組|訂閱並啟用|下載並啟用|下載中…|啟用|重新啟動遊戲|重試|無法使用|無法檢查部分相依項目。|啟用所有相依項目（{0}）|在 Steam 上查看|重新載入模組|已啟用",
            ["cs"] = "Závislosti modů|Vyžaduje {0}|Odebírat a povolit|Stáhnout a povolit|Stahování…|Povolit|Restartujte hru|Zkusit znovu|Nedostupné|Některé závislosti se nepodařilo ověřit.|Povolit všechny závislosti ({0})|Zobrazit na Steamu|Znovu načíst mody|Zapnuto",
            ["da"] = "Modafhængigheder|Kræves af {0}|Abonnér og aktivér|Hent og aktivér|Downloader…|Aktivér|Genstart spillet|Prøv igen|Utilgængelig|Nogle afhængigheder kunne ikke kontrolleres.|Aktivér alle afhængigheder ({0})|Vis på Steam|Genindlæs mods|Aktiveret",
            ["nl"] = "Vereiste mods|Vereist door {0}|Abonneren en activeren|Downloaden en activeren|Downloaden…|Inschakelen|Herstart het spel|Opnieuw proberen|Niet beschikbaar|Sommige vereisten konden niet worden gecontroleerd.|Alle vereiste mods inschakelen ({0})|Bekijk op Steam|Mods herladen|Ingeschakeld",
            ["fi"] = "Modien riippuvuudet|Tarvitaan modiin {0}|Tilaa ja ota käyttöön|Lataa ja ota käyttöön|Ladataan…|Ota käyttöön|Käynnistä peli uudelleen|Yritä uudelleen|Ei saatavilla|Kaikkia riippuvuuksia ei voitu tarkistaa.|Ota riippuvuudet käyttöön ({0})|Näytä Steamissa|Lataa modit uudelleen|Käytössä",
            ["el"] = "Εξαρτήσεις mod|Απαιτείται από {0}|Εγγραφή και ενεργοποίηση|Λήψη και ενεργοποίηση|Λήψη…|Ενεργοποίηση|Επανεκκίνηση παιχνιδιού|Νέα προσπάθεια|Μη διαθέσιμο|Δεν ήταν δυνατός ο έλεγχος όλων των εξαρτήσεων.|Ενεργοποίηση εξαρτήσεων ({0})|Προβολή στο Steam|Επαναφόρτωση mods|Ενεργή",
            ["hu"] = "Modfüggőségek|Ehhez szükséges: {0}|Feliratkozás és aktiválás|Letöltés és aktiválás|Letöltés…|Engedélyezés|Indítsd újra a játékot|Újra|Nem érhető el|Egyes függőségeket nem sikerült ellenőrizni.|Függőségek engedélyezése ({0})|Megnézés a Steamen|Modok újratöltése|Bekapcsolva",
            ["it"] = "Dipendenze delle mod|Richiesto da {0}|Iscriviti e attiva|Scarica e attiva|Download…|Attiva|Riavvia il gioco|Riprova|Non disponibile|Impossibile verificare alcune dipendenze.|Attiva tutte le dipendenze ({0})|Vedi su Steam|Ricarica mod|Attivata",
            ["ja"] = "必要なMOD|{0} に必要|登録して有効化|ダウンロードして有効化|ダウンロード中…|有効化|ゲームを再起動|再試行|利用不可|一部の依存関係を確認できませんでした。|必要なMODをすべて有効化（{0}）|Steam で見る|MODを再読み込み|有効",
            ["ko"] = "필수 모드|{0}에 필요|구독 및 활성화|다운로드 및 활성화|다운로드 중…|활성화|게임 재시작|다시 시도|사용 불가|일부 필수 모드를 확인할 수 없습니다.|필수 모드 모두 활성화 ({0})|Steam에서 보기|모드 다시 불러오기|활성화됨",
            ["lt"] = "Modifikacijų priklausomybės|Reikalinga modifikacijai {0}|Prenumeruoti ir įjungti|Atsisiųsti ir įjungti|Siunčiama…|Įjungti|Paleiskite žaidimą iš naujo|Bandyti dar kartą|Nepasiekiama|Nepavyko patikrinti kai kurių priklausomybių.|Įjungti visas priklausomybes ({0})|Peržiūrėti „Steam“|Įkelti modifikacijas iš naujo|Įjungta",
            ["pl"] = "Zależności modów|Wymagane przez {0}|Subskrybuj i włącz|Pobierz i włącz|Pobieranie…|Włącz|Uruchom grę ponownie|Ponów|Niedostępne|Nie udało się sprawdzić niektórych zależności.|Włącz wszystkie zależności ({0})|Zobacz na Steam|Wczytaj mody ponownie|Włączono",
            ["pt"] = "Dependências dos mods|Necessário para {0}|Inscrever-se e ativar|Baixar e ativar|Baixando…|Ativar|Reiniciar o jogo|Tentar novamente|Indisponível|Não foi possível verificar algumas dependências.|Ativar todas as dependências ({0})|Ver no Steam|Recarregar mods|Ativada",
            ["ro"] = "Dependențele modurilor|Necesar pentru {0}|Abonează-te și activează|Descarcă și activează|Se descarcă…|Activează|Repornește jocul|Reîncearcă|Indisponibil|Unele dependențe nu au putut fi verificate.|Activează toate dependențele ({0})|Vezi pe Steam|Reîncarcă modurile|Activată",
            ["ru"] = "Зависимости модов|Требуется для {0}|Подписаться и включить|Скачать и включить|Загрузка…|Включить|Перезапустите игру|Повторить|Недоступно|Не удалось проверить некоторые зависимости.|Включить все зависимости ({0})|Открыть в Steam|Перезагрузить моды|Включено",
            ["es"] = "Dependencias de mods|Necesario para {0}|Suscribirse y activar|Descargar y activar|Descargando…|Activar|Reinicia el juego|Reintentar|No disponible|No se pudieron comprobar algunas dependencias.|Activar todas las dependencias ({0})|Ver en Steam|Recargar mods|Activada",
            ["tr"] = "Mod bağımlılıkları|{0} için gerekli|Abone ol ve etkinleştir|İndir ve etkinleştir|İndiriliyor…|Etkinleştir|Oyunu yeniden başlat|Tekrar dene|Kullanılamıyor|Bazı bağımlılıklar kontrol edilemedi.|Tüm bağımlılıkları etkinleştir ({0})|Steam’de görüntüle|Modları yeniden yükle|Etkin",
            ["uk"] = "Залежності модів|Потрібно для {0}|Підписатися й увімкнути|Завантажити й увімкнути|Завантаження…|Увімкнути|Перезапустіть гру|Повторити|Недоступно|Не вдалося перевірити деякі залежності.|Увімкнути всі залежності ({0})|Переглянути в Steam|Перезавантажити моди|Увімкнено"
        };
    }
}
