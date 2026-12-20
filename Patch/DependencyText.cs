using System;
using System.Collections.Generic;

namespace CommunityPatch
{
    internal sealed class DependencyText
    {
        internal readonly string Heading, RequiredBy, Subscribe, Download, Downloading, Enable, Restart, Retry, Unavailable, Incomplete;

        internal DependencyText(string code)
        {
            var fields = Translations[code].Split('|');
            if (fields.Length != 10 || !fields[1].Contains("{0}") || Array.Exists(fields,string.IsNullOrWhiteSpace))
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
        }

        static readonly Dictionary<string,string> Translations = new Dictionary<string,string>
        {
            ["en"] = "Mod dependencies|Required by {0}|Subscribe|Download|Downloading…|Enable|Restart game|Retry|Unavailable|Some requirements could not be checked.",
            ["fr"] = "Dépendances des mods|Requis par {0}|S’abonner|Télécharger|Téléchargement…|Activer|Relancer le jeu|Réessayer|Indisponible|Certaines dépendances n’ont pas pu être vérifiées.",
            ["de"] = "Mod-Abhängigkeiten|Benötigt von {0}|Abonnieren|Herunterladen|Wird geladen…|Aktivieren|Spiel neu starten|Erneut versuchen|Nicht verfügbar|Einige Abhängigkeiten konnten nicht geprüft werden.",
            ["zh-cn"] = "模组依赖项|{0} 需要此模组|订阅|下载|正在下载…|启用|重启游戏|重试|不可用|无法检查部分依赖项。",
            ["zh-tw"] = "模組相依項目|{0} 需要此模組|訂閱|下載|下載中…|啟用|重新啟動遊戲|重試|無法使用|無法檢查部分相依項目。",
            ["cs"] = "Závislosti modů|Vyžaduje {0}|Odebírat|Stáhnout|Stahování…|Povolit|Restartujte hru|Zkusit znovu|Nedostupné|Některé závislosti se nepodařilo ověřit.",
            ["da"] = "Modafhængigheder|Kræves af {0}|Abonner|Download|Downloader…|Aktivér|Genstart spillet|Prøv igen|Utilgængelig|Nogle afhængigheder kunne ikke kontrolleres.",
            ["nl"] = "Vereiste mods|Vereist door {0}|Abonneren|Downloaden|Downloaden…|Inschakelen|Herstart het spel|Opnieuw proberen|Niet beschikbaar|Sommige vereisten konden niet worden gecontroleerd.",
            ["fi"] = "Modien riippuvuudet|Tarvitaan modiin {0}|Tilaa|Lataa|Ladataan…|Ota käyttöön|Käynnistä peli uudelleen|Yritä uudelleen|Ei saatavilla|Kaikkia riippuvuuksia ei voitu tarkistaa.",
            ["el"] = "Εξαρτήσεις mod|Απαιτείται από {0}|Εγγραφή|Λήψη|Λήψη…|Ενεργοποίηση|Επανεκκίνηση παιχνιδιού|Νέα προσπάθεια|Μη διαθέσιμο|Δεν ήταν δυνατός ο έλεγχος όλων των εξαρτήσεων.",
            ["hu"] = "Modfüggőségek|Ehhez szükséges: {0}|Feliratkozás|Letöltés|Letöltés…|Engedélyezés|Indítsd újra a játékot|Újra|Nem érhető el|Egyes függőségeket nem sikerült ellenőrizni.",
            ["it"] = "Dipendenze delle mod|Richiesto da {0}|Sottoscrivi|Scarica|Download…|Attiva|Riavvia il gioco|Riprova|Non disponibile|Impossibile verificare alcune dipendenze.",
            ["ja"] = "必要なMOD|{0} に必要|サブスクライブ|ダウンロード|ダウンロード中…|有効化|ゲームを再起動|再試行|利用不可|一部の依存関係を確認できませんでした。",
            ["ko"] = "필수 모드|{0}에 필요|구독|다운로드|다운로드 중…|활성화|게임 재시작|다시 시도|사용 불가|일부 필수 모드를 확인할 수 없습니다.",
            ["lt"] = "Modifikacijų priklausomybės|Reikalinga modifikacijai {0}|Prenumeruoti|Atsisiųsti|Siunčiama…|Įjungti|Paleiskite žaidimą iš naujo|Bandyti dar kartą|Nepasiekiama|Nepavyko patikrinti kai kurių priklausomybių.",
            ["pl"] = "Zależności modów|Wymagane przez {0}|Subskrybuj|Pobierz|Pobieranie…|Włącz|Uruchom grę ponownie|Ponów|Niedostępne|Nie udało się sprawdzić niektórych zależności.",
            ["pt"] = "Dependências dos mods|Necessário para {0}|Inscrever-se|Baixar|Baixando…|Ativar|Reiniciar o jogo|Tentar novamente|Indisponível|Não foi possível verificar algumas dependências.",
            ["ro"] = "Dependențele modurilor|Necesar pentru {0}|Abonează-te|Descarcă|Se descarcă…|Activează|Repornește jocul|Reîncearcă|Indisponibil|Unele dependențe nu au putut fi verificate.",
            ["ru"] = "Зависимости модов|Требуется для {0}|Подписаться|Скачать|Загрузка…|Включить|Перезапустите игру|Повторить|Недоступно|Не удалось проверить некоторые зависимости.",
            ["es"] = "Dependencias de mods|Necesario para {0}|Suscribirse|Descargar|Descargando…|Activar|Reinicia el juego|Reintentar|No disponible|No se pudieron comprobar algunas dependencias.",
            ["tr"] = "Mod bağımlılıkları|{0} için gerekli|Abone ol|İndir|İndiriliyor…|Etkinleştir|Oyunu yeniden başlat|Tekrar dene|Kullanılamıyor|Bazı bağımlılıklar kontrol edilemedi.",
            ["uk"] = "Залежності модів|Потрібно для {0}|Підписатися|Завантажити|Завантаження…|Увімкнути|Перезапустіть гру|Повторити|Недоступно|Не вдалося перевірити деякі залежності."
        };
    }
}
