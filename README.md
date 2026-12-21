# LearnLock

LearnLock er en lås, der starter, når et barn logger ind på Windows. Før computeren kan bruges, skal barnet:

1. vælge ét af tre emner: **Kunstig intelligens (AI)**, **Rummet og planeter** eller **Kroppen og sundhed**,
2. se en kort YouTube-video om emnet til ende (på engelsk, med engelske undertekster),
3. svare på **10 spørgsmål** og have mindst **7 rigtige (70 %)**.

Lavet til børn på 9 til 13 år. En voksen kan altid låse op: tryk **Ctrl+Alt+G**, og skriv forælder-PIN.

## Hent og installer

1. Gå til **Releases** (til højre på repoets forside), og hent **LearnLock-Setup.exe**.
2. Dobbeltklik på filen. Windows viser måske **"Windows beskyttede din pc"**, fordi programmet ikke er signeret med et købt certifikat: tryk **Flere oplysninger** og så **Kør alligevel**.
3. Svar **Ja**, når Windows spørger om administratorrettigheder.
4. Guiden viser pc'ens konti. Sæt flueben ved børnenes konti, vælg en forælder-PIN (4 til 8 cifre), og tryk **Installer**.
5. Færdig. Næste gang barnet logger ind, starter LearnLock. Tryk på **Prøv låsen nu** i guiden for at se den selv (intet gemmes).

**Ændre senere** (børn, PIN, sprog): kør LearnLock-Setup.exe igen, eller vælg LearnLock under **Indstillinger > Apps** > **Rediger**.
**Afinstaller**: **Indstillinger > Apps > LearnLock > Afinstaller**.

### Krav

- Windows 10 eller 11 (64-bit).
- Microsoft Edge WebView2 Runtime. Den følger med Windows 11 og opdaterede Windows 10; guiden siger til og giver et link, hvis den mangler.
- Internet, for at videoerne kan afspilles.
- **Børnene skal have standardkonti**, ikke administratorkonti, og du skal selv have en administratorkonto med adgangskode. Guiden advarer, hvis et barn er administrator. En administrator kan altid fjerne LearnLock.

## Sådan oplever barnet det

- **Emnevalg**: tre store kort. Hvert emne har 6 eller 7 videoer, og barnet får en, det ikke har set for nylig.
- **Video**: man kan sætte på pause, spole tilbage og gøre videoen langsommere, men ikke springe frem eller afspille hurtigere.
- **Quiz**: 10 spørgsmål med 4 svarmuligheder, trukket tilfældigt fra 12 pr. video, i ny rækkefølge hver gang.
- **Bestået** (7 eller flere): barnet ser de spørgsmål, det svarede forkert på, med det rigtige svar, og kan bruge computeren.
- **Ikke bestået**: barnet ser hvilke spørgsmål der var forkerte (men ikke svarene), ser videoen igen og får en ny quiz.
- **Voksen-genvej: Ctrl+Alt+G** åbner PIN-feltet, også midt i videoen (på dansk tastatur virker AltGr+G også). Der er ingen synlig knap, så børnene ikke kan gætte koder. Efter 3 forkerte forsøg skal man vente 30 sekunder, og ventetiden fordobles op til 5 minutter.

## Indstillinger

Sprog, hyppighed, PIN og Jobliste vælges i guiden. Resten står i `C:\ProgramData\LearnLock\config.json` (åbn Notesblok som administrator for at rette den):

| Indstilling | Standard | Betydning |
|---|---|---|
| `language` | `"en"` | Knapper og beskeder: `"en"` (engelsk) eller `"da"` (dansk). Spørgsmålene er på engelsk. |
| `frequency` | `"everyLogon"` | `"everyLogon"`: ved hvert login. `"oncePerDay"`: kun indtil lektionen er bestået én gang den dag. |
| `questionsPerQuiz` | `10` | Antal spørgsmål pr. quiz. |
| `passPercent` | `70` | Hvor mange procent der skal være rigtige (70 % af 10 = 7). |
| `onFail` | `"rewatch"` | Ved dumpet quiz: `"rewatch"` = se videoen igen først, `"retry"` = ny quiz med det samme. |
| `offlineFallback` | `"quiz"` | Uden internet: `"quiz"` = quizzen uden videoen, `"pin"` = en voksen skal låse op. |
| `captions` | `true` | Engelske undertekster slået til. |
| `allowSlowerPlayback` | `true` | Barnet må gøre videoen langsommere (aldrig hurtigere). |
| `parentPin` | | Skrives af guiden. Ret den ikke i hånden. |

En ny installation bevarer dine ændringer. Har du selv rettet videoer eller spørgsmål, beholdes de også; ellers følger de nyeste videoer med. Guiden kan erstatte dine rettelser, hvis du sætter flueben ved det.

## Videoerne og spørgsmålene

20 videoer og 240 spørgsmål. Barnet får en video, det ikke har set for nylig, og emnekortet viser, hvor mange der er set.

| Emne | Video | Kanal | Længde |
|---|---|---|---|
| AI | [The Turing test: Can a computer pass for a human?](https://www.youtube.com/watch?v=3wLqsRLvV-c) | TED-Ed (Alex Gendler) | ca. 5 min |
| AI | [What is Machine Learning?](https://www.youtube.com/watch?v=OeU5m6vRyCk) | Code.org (CodeAI) | ca. 3 min |
| AI | [Training Data and Bias](https://www.youtube.com/watch?v=x2mRoFNm22g) | Code.org (CodeAI) | ca. 3 min |
| AI | [How Computer Vision Works](https://www.youtube.com/watch?v=2hXG8v8p0KM) | Code.org (CodeAI) | ca. 6 min |
| AI | [How Chatbots and Large Language Models Work](https://www.youtube.com/watch?v=X-AWdfSFCHQ) | Code.org (CodeAI) | ca. 7 min |
| AI | [How computers translate human language](https://www.youtube.com/watch?v=X4BmV2t83SM) | TED-Ed (Ioannis Papachimonas) | ca. 5 min |
| Rummet | [Solar System 101](https://www.youtube.com/watch?v=libKVRa01L8) | National Geographic | ca. 4 min |
| Rummet | [Is space trying to kill us?](https://www.youtube.com/watch?v=iX2w3q_O25c) | TED-Ed (Ron Shaneyfelt) | ca. 3 min |
| Rummet | [Sun 101](https://www.youtube.com/watch?v=2HoTK_Gqi2Q) | National Geographic | ca. 5 min |
| Rummet | [Moon 101](https://www.youtube.com/watch?v=6AviDjR9mmo) | National Geographic | ca. 3 min |
| Rummet | [Mars 101](https://www.youtube.com/watch?v=D8pnmwOXhoY) | National Geographic | ca. 4 min |
| Rummet | [Saturn 101](https://www.youtube.com/watch?v=epZdZaEQhS0) | National Geographic | ca. 4 min |
| Rummet | [Reasons for the seasons](https://www.youtube.com/watch?v=DD_8Jm5pTLk) | TED-Ed (Rebecca Kaplan) | ca. 5 min |
| Kroppen | [How do lungs work?](https://www.youtube.com/watch?v=8NUxvJS-_0k) | TED-Ed (Emma Bryce) | ca. 3 min |
| Kroppen | [How the heart actually pumps blood](https://www.youtube.com/watch?v=ruM4Xxhx32U) | TED-Ed (Edmond Hui) | ca. 4 min |
| Kroppen | [How your digestive system works](https://www.youtube.com/watch?v=Og5xAdC8EUI) | TED-Ed (Emma Bryce) | ca. 5 min |
| Kroppen | [How does your immune system work?](https://www.youtube.com/watch?v=PSRJfaAYkW4) | TED-Ed (Emma Bryce) | ca. 5 min |
| Kroppen | [What causes cavities?](https://www.youtube.com/watch?v=zGoBFU1q4g0) | TED-Ed (Mel Rosenberg) | ca. 5 min |
| Kroppen | [How playing an instrument benefits your brain](https://www.youtube.com/watch?v=R0JKCYZ8hng) | TED-Ed (Anita Collins) | ca. 5 min |
| Kroppen | [How do your kidneys work?](https://www.youtube.com/watch?v=FN3MFhYPWWo) | TED-Ed (Emma Bryce) | ca. 4 min |

Hvert video-ID er slået op hos YouTube, og spørgsmålene bygger på fakta, som kilder om netop den video bekræfter (undertekster, lektionssider og National Geographics materiale). Hele udskrifter kunne ikke hentes, så se gerne videoerne igennem, og ret et spørgsmål, hvis det ikke passer.

Videoen "How does artificial intelligence learn?" er taget ud, fordi TED advarer om blinkende lys i den, og barnet ikke kan springe over i låsen.

TED-Ed er lavet til lidt ældre børn (ca. 11 til 15 år). For de yngste hjælper underteksterne og muligheden for at gøre videoen langsommere.

### Ret eller tilføj videoer

Alt ligger i `C:\ProgramData\LearnLock\content.json` (ret den som administrator). En video ser sådan ud:

```json
{
  "id": "space-my-new-video",
  "youtubeId": "libKVRa01L8",
  "title": "Solar System 101",
  "channel": "National Geographic",
  "seconds": 240,
  "questions": [
    {
      "id": "q01",
      "text": "How many planets are in our solar system?",
      "options": ["Seven", "Eight", "Nine", "Twelve"],
      "answer": 1
    }
  ]
}
```

- `youtubeId`: de 11 tegn efter `watch?v=` i YouTube-linket. Videoen skal tillade indlejring; det gør de fleste.
- `answer`: nummeret på det rigtige svar, **talt fra 0** (0 = første, 1 = anden ...). Rækkefølgen blandes alligevel på skærmen.
- `seconds`: videoens længde i sekunder. Hver video skal have mindst 10 spørgsmål.

Tjek dine rettelser bagefter (i en kommandoprompt):

```
"C:\Program Files\LearnLock\LearnLock.exe" --check "%TEMP%\learnlock-check.txt" & notepad "%TEMP%\learnlock-check.txt"
```

Har `content.json` fejl, viser LearnLock en fejlbesked til barnet, og kun forælder-PIN (Ctrl+Alt+G) kan låse op.

## Sikkerhed: hvad LearnLock kan, og hvad den ikke kan

LearnLock er en hjælp til gode vaner, ikke en bankboks. Med en standardkonto er der dog ikke mange veje udenom.

**Det gør LearnLock:**
- Fylder hele skærmen, ligger altid øverst og dækker også ekstra skærme.
- Blokerer Windows-tasten, Alt+Tab, Alt+F4, Alt+Esc, Ctrl+Esc og Ctrl+Shift+Esc.
- Starter igen inden for et minut, hvis den bliver lukket (fx fra Jobliste). Er dagens lektion klaret i det login, lukker den bare igen.
- Kan slå Jobliste (Task Manager) fra på børnenes konti (afkrydsning i guiden). Det virker først, når barnet har været logget ind én gang.
- Børnene kan ikke ændre indstillinger, spørgsmål, PIN eller selve programmet: mapperne er skrivebeskyttede for almindelige brugere.
- Siden kan ikke forlades: links til YouTube åbner ingenting, og der er ingen adresselinje.
- De rigtige svar sendes først til skærmen, efter quizzen er afleveret og bestået.
- Afspilleren bruger YouTubes "privatlivsforbedrede" tilstand (youtube-nocookie.com).

**Det kan LearnLock ikke:**
- **Ctrl+Alt+Del** kan intet program blokere. Derfra kan barnet logge ud eller åbne Jobliste og lukke LearnLock, som så starter igen inden for et minut.
- En **administratorkonto** kan altid slå LearnLock fra.
- YouTube kan vise **reklamer** på videoer fra kanaler, der tjener penge på dem.
- Uden internet kan videoen ikke vises. Standard er, at barnet så kan tage quizzen uden video; sæt `offlineFallback` til `"pin"`, hvis du hellere selv vil tage stilling.
- Er LearnLocks egne filer i stykker (fx `config.json`), låser den **ikke**, så ingen bliver låst ude. Det står i loggen.

## Grafik

Alle billeder og ikoner er vektorgrafik tegnet til LearnLock, og siden skalerer med skærmen, så den er skarp fra en lille bærbar til 4K. Videoen fylder så meget som muligt, så YouTube vælger en skarpere udgave. Skrifttypen Poppins er bygget ind (SIL Open Font License, `web/poppins-license.txt`).

## Fejlfinding

- **Log**: `%LOCALAPPDATA%\LearnLock\learnlock.log` på barnets konto (fx `C:\Users\Emma\AppData\Local\LearnLock\learnlock.log`).
- **Installationens log**: `%TEMP%\LearnLock-setup.log` ved en automatisk installation; guiden viser forløbet på skærmen.
- **Videoen vil ikke starte**: tjek internettet. En video, YouTube ikke vil afspille indlejret, springes over, og barnet får en anden video om emnet.
- **WebView2 mangler eller går ned**: LearnLock viser en enkel boks, hvor en voksen kan skrive PIN-koden.
- **Glemt PIN**: log ind på din egen administratorkonto, og kør LearnLock-Setup.exe igen (vælg "Skift forælder-PIN").

## Automatisk installation (til IT-folk)

```
LearnLock-Setup.exe --setup --silent --users Emma,Oliver --pin 1234 [--language da] [--frequency oncePerDay] [--disable-taskmanager] [--log C:\sti\setup.log]
"C:\Program Files\LearnLock\LearnLock.exe" --uninstall --silent [--keep-settings]
```

Skal køres som administrator. Exit-kode 0 = ok, 1 = fejl (se loggen), 5 = ikke administrator.

## Sådan bygges og testes den

Hver ændring bygges og testes af GitHub Actions på en rigtig Windows-maskine (`.github/workflows/build.yml`):

- Enhedstests af logikken (quiz, bedømmelse, PIN, låsetilstand, installationens beslutninger).
- **Selvtest**: LearnLock åbner siden i WebView2 og prøver at afspille hver video; resultatet står i loggen, og skærmbilleder ligger under workflowets "Artifacts". YouTube beder ofte build-maskinen (et datacenter) om at "bekræfte, at du ikke er en robot", så en video, der ikke spiller dér, giver kun en advarsel. En kontrolvideo viser, at selve afspilleren virker. Kan en video ikke spille hjemme, står YouTubes egen forklaring i `learnlock.log`.
- **Installation**: en testkonto oprettes, LearnLock installeres automatisk og kontrolleres (filer, rettigheder, planlagt opgave, PIN, Apps-listen), installeres igen og afinstalleres.
- **Ny udgave**: udgiv en release på GitHub (Releases > Draft a new release, nyt tag som `v1.0.1`). Workflowet bygger og tester LearnLock-Setup.exe og hæfter den på releasen efter ca. 5 minutter.

Lokalt (alle platforme med .NET 8 SDK og Node.js med Playwright):

```
dotnet test tests/LearnLock.Tests
dotnet build tools/LearnLock.Harness -c Release
node tests/ui/run.mjs tools/LearnLock.Harness/bin/Release/net8.0/LearnLock.Harness.dll out/ui-shots
dotnet publish src/LearnLock -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o out/publish
```

Den samme fil er installationsguide, lås og afinstallation: hentet (fx `LearnLock-Setup.exe` i Overførsler) starter den guiden; installeret i `C:\Program Files\LearnLock` er den låsen (`--lock`).
