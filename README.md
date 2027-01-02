# Énekvetítő

Windows 10/11 alatt futó alkalmazás egyházi énekek (és képek, videók) projektorra vetítéséhez.
Az énekek egy UTF-8 kódolású szövegfájlból töltődnek be, a vetítés fekete hátterű, fehér szövegű, teljes képernyős ablakban történik. A kezelőfelület és a vetítőablak külön van, így a kezelő a saját képernyőjén dolgozik, a közönség pedig csak a vetített tartalmat látja.

## Főbb funkciók

- Énekek betöltése szövegfájlból, versszakokra bontva, egyéni (beállítható) elválasztókkal
- Külön kezelőablak és vetítőablak, kijelzőválasztással (projektor, második monitor)
- Teljes képernyő a választott kijelzőn, Esc-re visszaállás ablakos módba
- A szöveg automatikusan a lehető legnagyobb betűméretre igazodik, átméretezéskor is
- Betűtípus és legnagyobb betűméret állítható
- Előző / következő versszak gombok és billentyűk
- Énekrend: énekek, képek és videók előre összeállított, mentett sorrendje
- Elsötétítés: egy gombbal (vagy a B billentyűvel) fekete réteg kerül a vetítőre, újabb megnyomásra ugyanott folytatódik
- Élő előnézet a kezelőablakban: kicsinyített kép a vetítőről, mellette a következő lépés szövege
- Videó hangereje és némítása a kezelőablakból
- Sötét/világos kezelőfelület, a vetítés szöveg- és háttérszíne állítható
- Háttérkép az énekszövegek mögött, a szöveg egérrel mozgatható az előnézeten
- Páros vetítés énekrendből: két szöveg egyszerre, a másodlagosnak külön színnel és mérettel
- Hibás fájl esetén érthető magyar hibaüzenet, az alkalmazás nem omlik össze

## Gyors használat

1. Indítsd az `EnekVetito.exe` fájlt. Induláskor az utoljára használt énekfájlt tölti be, ennek hiányában a `sample\enekek.txt` mintafájlt.
2. **Énekfájl megnyitása…** (Ctrl+O) gombbal válaszd ki a saját énekfájlodat.
3. A **Vetítés kijelzője** listában válaszd ki a projektort, majd kattints a **Vetítés indítása** gombra.
4. A **Teljes képernyő** gombbal (vagy az „Induláskor teljes képernyőn" jelölővel) a vetítés kitölti a kijelzőt.
5. Válassz egy éneket a listából, és az **Előző versszak** / **Következő versszak** gombokkal léptess.

Több kijelzőhöz Windowsban állítsd „Kijelzők kiterjesztése" módra (Win+P). Másolás módban a program egyetlen kijelzőt lát.

## Az énekfájl formátuma

Az énekfájl sima szöveg, **UTF-8** kódolással (Jegyzettömb → Mentés másként → Kódolás: UTF-8). A magyar ékezetek és más Unicode-karakterek támogatottak. A UTF-16 és a hibás UTF-8 fájlt a program visszautasítja, és ezt egyértelműen jelzi.

### Elválasztók (alapértékek)

| Elem | Alapérték | Jelentés |
|---|---|---|
| Énekelválasztó | `#` | Új ének kezdete |
| Versszak-elválasztó | `\|` | Versszakok határa az éneken belül |
| Sorelválasztó | `/` | Sortörés a versszakon belül |

### Szabályok

- Minden ének **éneksorszámmal** kezdődik: 1–4 számjegy (0–9999). A számot szóköz, vagy `.`, `:`, `)` követheti. Példa: `#12 Első sor/Második sor|Új versszak`.
- A fájlban lévő valódi sortörések **szóközként** viselkednek, ezért a fájl szabadon tördelhető. Kivétel, ha valamelyik elválasztó `\n`-t tartalmaz (lásd lent).
- Az üres sorokat és üres versszakokat a program kihagyja.
- A hibás énekblokkot (hiányzó vagy túl hosszú sorszám, nincs szöveg) kihagyja és jelzi, a többi ének betöltődik. Az **Üzenetek megtekintése…** gomb mutatja a részleteket.
- Ismétlődő sorszámnál figyelmeztetést ad, de mindkét ének megjelenik a listában.
- Címsor nincs, csak sorszám és szöveg.

### Példa

```text
#1 Isten, áldd meg a magyart/Jókedvvel, bőséggel,/Nyújts feléje védő kart,/
Ha küzd ellenséggel;
|
Őseinket felhozád/Kárpát szent bércére,/Általad nyert szép hazát/Bendegúznak vére.

#23 Az Úr az én pásztorom; nem szűkölködöm./Füves legelőkön héverésztet engem.
```

A teljes minta a `sample\enekek.txt` fájlban található.

### Más elválasztók beállítása

Kattints a fejléc **⚙ Beállítások** gombjára, és az **Énekfájl formátuma** részen írd át a három elválasztót (sor, versszak, ének), majd kattints az **Alkalmaz és újratöltés** gombra. A program ellenőrzi az értékeket, újraolvassa a fájlt, és elmenti a beállítást. Az **Alapértelmezett** gomb visszaállítja a `/`, `|`, `#` értékeket.

- Az elválasztó több karakteres is lehet (pl. `###`, `§§`).
- Escape-jelek: `\n` (új sor), `\t` (tabulátor), `\\` (visszaper), `\u00A7` (Unicode-karakter, itt a `§`).
- Nem lehet üres, és nem tartalmazhat számjegyet.
- A durvább elválasztó (ének > versszak > sor) nem lehet azonos a finomabbal, és nem lehet része annak. A finomabb elválasztó lehet része a durvábbnak (pl. sor: `\n`, versszak: `\n\n`).

Példa újsor-alapú formátumra (sor = `\n`, versszak = `\n\n`, ének = `###`):

```text
###12
Első sor
Második sor

Új versszak első sora
###13
...
```

## Énekrend

Az **Énekrend** fülön előre összeállíthatod a vetítés sorrendjét, például az előző napon.

- **Ének hozzáadása:** a kiválasztott ének a „Hozzáadás az énekrendhez" gombbal, vagy sorszámok beírásával (pl. `12, 45, 100`).
- **Kép és videó:** a **＋ Kép…** és **＋ Videó…** gombbal, egyszerre több fájl is.
- **Sorrend:** ▲ és ▼ gombbal mozgathatod az elemeket, a **Törlés** gombbal vagy a Delete billentyűvel törölheted őket.
- **Vetítés innen:** a gombbal vagy az elemre duplán kattintva az adott elemtől indul a vetítés.
- **Mentés:** `.enekrend` fájlba (olvasható JSON). Az utoljára használt énekrendet a program induláskor automatikusan megnyitja.
- **Továbblépés:** ha az „Az ének végén lépjen tovább a következő énekrendi elemre" jelölő be van kapcsolva, az utolsó versszak után a Következő versszak gomb a következő elemre lép. Visszafelé az előző ének utolsó versszakára ugrik. Az **Előző elem** / **Következő elem** gombok ettől függetlenül mindig működnek.
- **Hiányzó elemek:** ha egy ének vagy fájl nem található, az elem mellett „⚠ hiányzik" jelzés látszik, de a program nem omlik össze.
- **Mentetlen módosítás:** bezáráskor vagy váltáskor a program rákérdez.

A képeket és videókat az énekrend fájlhoz képest **relatív útvonallal** menti, ha lehet. Ha az énekrendet és a médiafájlokat egy mappába (vagy pendrájvra) teszed, a gépek között is hordozható marad. Az énekeket **sorszám** alapján azonosítja, és az énekfájl útvonalát is eltárolja.

### Üres képernyő két ének között

A legegyszerűbb megoldás egy fekete kép: készíts egy fekete PNG-t (pl. 1920×1080), és vedd fel az énekrendbe a **＋ Kép…** gombbal, ahol üres képernyőre van szükség. Ugyanazt a képet többször is felveheted.

### Képek és videók

- **Kép:** a vetítőablak arányosan kifeszíti, fekete háttéren. Támogatott: JPG, PNG, BMP, GIF, TIFF. A telefonnal készült, EXIF-tájolású fotókat a program nem forgatja automatikusan, ezeket előre forgasd el.
- **Videó:** automatikusan elindul. A kezelőablakban Lejátszás, Szünet és Elölről gomb jelenik meg. Javasolt formátum: **MP4 (H.264 kép, AAC hang)**. A lejátszás a Windows beépített kodekjeit használja; a „Windows N" kiadásokon a Media Feature Pack szükséges. A kezelőablakban hangerőcsúszka és némítás gomb is van; a hangerőt a program megjegyzi, a némítás induláskor mindig ki van kapcsolva. A csúszka csak a program videólejátszóját érinti, a Windows saját hangerejétől független. A videó végén az utolsó kép marad a vetítőn, és nem lép magától tovább.

## Háttérkép, szöveg mozgatása, páros vetítés

- **Háttérkép:** a **⚙ Beállítások → Háttérkép** résznél választható egy JPG, PNG vagy BMP kép, amely az énekszövegek mögött látszik (képeknél és videóknál nem). A kép kitölti a képernyőt, a képarány megmarad, ezért a széle levágódhat. Az **Elsötétítés az olvashatóságért** csúszkával halványítható, hogy a szöveg jól olvasható maradjon. Az **Eltávolítás** gomb kikapcsolja. A háttérkép minden énekre egyformán érvényes, a háttérszín a kép alatt marad (fallback, és a képek/videók mögött is az látszik).
- **Szöveg mozgatása:** a kezelőablakban a **Most látszik** kicsinyített képen egérrel megfogható és elhúzható a szöveg. Az eltolás a vetítés méretének arányában tárolódik, ezért bármilyen felbontáson ugyanott lesz, és minden versszakra érvényes. Páros vetítésnél az **Együtt mozgatás** jelölővel dönthető el, hogy a két szöveg együtt mozog (alapértelmezés), vagy csak az mozog, amelyiket megfogod (a kurzorhoz közelebbi szövegblokk). A **⟲ Alaphelyzet** gomb mindkét szöveget visszaállítja a középre igazított helyzetbe. Mozgatás után a betűméret nem kicsinyedik: ha a szöveg nagy, a képernyő szélén kilóghat és levágódhat.
- **Páros vetítés (két szöveg egyszerre):** csak az énekrendben lévő énekeknél működik. Először a **Vezérlés** részen be kell kapcsolni a **Páros vetítés** jelölőt. A párosítás előkészíthető az **Énekrend** fülön (egy ének kijelölése után a **Párosítás** résznél), vagy élőben, a **Vezérlés → Páros szöveg: beszúrás / kuka** résznél. Két forrás közül lehet választani:
  - **Ugyanazon ének másik versszaka:** alapból a következő versszak látszik az aktuális alatt, egyesével lépve. Rögzíthető egy tetszőleges versszak is (például a refrén), amely akkor végig látszik.
  - **Másik ének párhuzamosan:** egy másik ének (a megadott sorszámmal) versszaka látszik az elsődleges alatt, például fordításnál. Alapból az azonos sorszámú versszak, de rögzíthető egy adott versszak is. Ha a két énekben eltér a versszakok száma, a lépés az elsődleges énekhez igazodik: a rövidebb páros ének hiányzó versszakainál a másodlagos szöveg üres, a hosszabb páros ének felesleges versszakai nem jelennek meg. A program ezt figyelmeztetéssel jelzi.
  - **Páros versszak:** a legördülő listában az **Automatikus** mellett bármelyik versszak kiválasztható.
  - **✚ Beszúrás:** élőben megadható egy ének sorszáma és versszaka, és a gombbal a most vetített énekhez kerül (az énekrend ezzel módosul, mentés után megmarad). Az elrejtett páros szöveget is visszahozza.
  - **🗑 Kuka:** elrejti a páros szöveget a vetítésről (csak az aktuális elemre és az elem váltásáig). Végleg a **Párosítás → Nincs** beállítással szüntethető meg.
- **Másodlagos szöveg stílusa:** a **⚙ Beállítások → Másodlagos szöveg** résznél a színe állítható, a mérete az elsődleges méretének százalékában (30–100%). A betűtípus közös, ezért nem állítható külön. A méret azért relatív, mert az elsődleges szöveg automatikusan a lehető legnagyobbra igazodik az ablakhoz.
- **Morph animáció:** páros vetítésnél a versszakváltás, a beszúrás és a kuka finoman átúszik. Az azonos szövegű blokk mozog és méretet, színt vált (például a „következő” versszak előlép „aktuálissá”), az új szöveg előtűnik, az elmaradó elhalványul. A **⚙ Beállítások → Animáció** résznél kikapcsolható, az időtartama 150–1200 ms között állítható. Egy szöveges vetítésnél (páros szöveg nélkül) nincs animáció, a váltás azonnali.
- A párosítás az énekrenddel együtt mentődik. Énekfájlból közvetlenül kiválasztott énekeknél a páros vetítés nem érvényesül.

## OBS-be vetítés

A vetített énekszöveg két módon vihető be az OBS Studióba.

**1. Böngészőforrás (ajánlott).** A program helyi webszervert indít, és a szöveget tiszta, átlátszó hátterű weboldalként adja az OBS-nek.
- A **⚙ Beállítások → OBS kimenet** résznél kapcsold be a **OBS kimenet bekapcsolása** jelölőt. A port alapértelmezése 8765, a program megjegyzi a beállítást, és induláskor is elindítja a szervert.
- Az OBS-ben: **Források → + → Böngésző**, az URL-be a program által mutatott cím kerül (alapból `http://localhost:8765/`), szélesség 1920, magasság 1080.
- A szöveg ugyanazt a betűtípust, színt, elrendezést, eltolást, másodlagos szöveget és morph animációt kapja, mint a vetítés, de az OBS vásznához igazodik. Elsötétítésnél a szöveg eltűnik.
- A `?bg=1` végű cím (`http://localhost:8765/?bg=1`) a háttérszínt és a háttérképet is megjeleníti, elsötétítésnél pedig fekete képet ad.
- **Képek és videók:** a böngészőforrás a képeket és a videókat is megjeleníti (a képarány megmarad, a szélén átlátszó sáv marad). A videó az OBS böngészőjében külön lejátszóban fut, de a kezelőablak **Lejátszás**, **Szünet** és **Elölről** gombját, a hangerőt és a némítást követi, elsötétítéskor pedig megáll, és utána folytatódik. Mivel két külön lejátszó fut (a vetítőablak és az OBS), a kép néhány tizedmásodpercet eltérhet egymástól. A videó hangját az OBS-ben a böngészőforrás hangsávja adja: ha nem szeretnéd, hogy a hang kétszer szóljon, némítsd az OBS keverőjében a forrást, vagy a vetítőablak hangját a Windows hangerő-keverőjében.
- **Videóformátum az OBS-ben:** az OBS böngészője az MP4-et (H.264 képpel és AAC hanggal) és a WebM-et játssza le megbízhatóan. A WMV, AVI és MOV fájlok a vetítőablakban lejátszódhatnak, az OBS-ben viszont nem. Ilyenkor alakítsd MP4-re. A TIFF képeket a program automatikusan PNG-vé alakítja az OBS számára.
- A szerver csak ezen a számítógépen érhető el (localhost). Ha az OBS másik gépen fut, a program helyett az alábbi 2. módot használd, vagy a Windows tűzfalon és URL-foglaláson (`netsh http add urlacl`) külön engedélyezd.
- Ha a megadott port foglalt, a program ezt jelzi, és kikapcsolja a kimenetet. Válassz másik portot.
- Ha a Windows „nincs jogosultság" üzenetet ad a port megnyitásakor, futtasd egyszer rendszergazdaként: `netsh http add urlacl url=http://localhost:8765/ user=%USERNAME%` (a port számát cseréld a sajátodra).

**2. Ablakrögzítés (beállítás nélkül).** Az OBS-ben **Források → + → Ablakrögzítés**, és válaszd a **Vetítés** ablakot (rögzítési mód: *Windows 10 (1903 és újabb)*). Átlátszóság nincs, ezért a vetítés háttérszínét állítsd zöldre (`#00FF00`), és az OBS-ben tegyél a forrásra **Chroma Key** szűrőt. Teljes képernyős vetítést is rögzít, és a képek, videók is látszanak.

## Elsötétítés és előnézet

- **Elsötétítés:** a kezelőablak **Elsötétítés (B)** gombja vagy a **B** billentyű fekete réteget tesz a vetítőablakra, a háttérszíntől függetlenül. Újabb megnyomásra a vetítés ugyanott folytatódik. Videónál a lejátszás is szünetel, és a visszakapcsoláskor csak akkor indul újra, ha előtte is játszott. Elsötétítés alatt is lehet versszakot vagy elemet váltani: a változás a visszakapcsoláskor válik láthatóvá. Az elsötétítést a kezelőablak piros felirata jelzi.
- **Előnézet:** a kezelőablakban a **Most látszik (élő)** mező a vetítőablak kicsinyített képe: ugyanazzal a betűtípussal, színekkel, sortöréssel és elsötétítéssel, mint a vásznon, a vetítőablak tényleges méretén renderelve. Képnél a kép látszik, videónál felirat (nem mozgókép, hogy gyenge gépen se terhelje a programot). A **Következő** mező azt mutatja, ami a „Következő versszak” lépésre jelenne meg; az ének végén, ha az automatikus továbblépés be van kapcsolva, a következő énekrendi elem látszik. Az előnézet a vetítőablak megnyitása nélkül is működik, ilyenkor a kiválasztott kijelző méretével számol.

## Billentyűk

**Vetítőablak** (előbb kattints rá, mert a fókusz alapból a kezelőablaknál marad):

| Billentyű | Művelet |
|---|---|
| →, ↓, PageDown, Szóköz, Enter | Következő versszak |
| ←, ↑, PageUp, Backspace | Előző versszak |
| Home / End | Első / utolsó versszak |
| B | Elsötétítés be/ki |
| Esc | Kilépés a teljes képernyőből |

**Kezelőablak:**

| Billentyű | Művelet |
|---|---|
| PageDown / PageUp | Következő / előző versszak |
| B | Elsötétítés be/ki (szövegmezőbe gépelés közben nem működik) |
| Ctrl+O | Énekfájl megnyitása |
| Delete (az énekrend listában) | Kijelölt elem törlése |

A kezelőgombok önmagukban is elegendők, a billentyűk csak kényelmi funkciók.

## Fordítás

### GitHub Actions (telepítés nélkül)

A repóban lévő `.github/workflows/build.yml` minden pushnál lefordítja az alkalmazást. Az **Actions** fülön a lefutott build **Artifacts** részéből letölthető az `EnekVetito-portable` ZIP, benne az `EnekVetito.exe` fájllal.

### Saját gépen

Előfeltétel: Windows 10/11 és a .NET SDK 10 (`winget install Microsoft.DotNet.SDK.10`). Ha csak a .NET 8 SDK van meg, írd át a `.csproj`-ban a `TargetFramework` értékét `net8.0-windows`-ra.

```powershell
# fordítás és indítás
dotnet run -c Release

# önálló, telepítés nélkül futtatható exe
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Az eredmény a `publish\EnekVetito.exe`. A `sample` mappát érdemes mellé másolni.

## Hordozható használat

Az exe önálló (a .NET futtatókörnyezet benne van), telepítés nélkül, akár pendrájvról is fut. Ha az exe mellett van egy `portable.txt` nevű fájl, a program a beállításait (`settings.json`) az exe mappájába menti, különben a `%AppData%\EnekVetito\` mappába.

Az első indításnál a Windows SmartScreen figyelmeztethet, mert az exe nincs digitálisan aláírva: **További információ → Futtatás mégis**. Letöltött ZIP-nél előbb kattints jobb gombbal a ZIP-re → Tulajdonságok → **Feloldás**, és csak utána csomagold ki.

## Projekt felépítése

```
EnekVetito.csproj
app.manifest                    (monitoronkénti DPI-tudatosság)
App.xaml / App.xaml.cs
sample/enekek.txt               (minta énekfájl)
Models/
  Hymn.cs                       (ének, versszak)
  ParseResult.cs                (feldolgozás eredménye, figyelmeztetések)
  PlaylistItem.cs               (énekrendi elem)
Services/
  HymnFormatException.cs        (felhasználónak szánt hibaüzenet)
  SeparatorSet.cs               (elválasztók, escape-ek, ellenőrzés)
  HymnFileReader.cs             (fájlbeolvasás, szigorú UTF-8)
  HymnParser.cs                 (szövegfeldolgozás: énekek, versszakok, sorok)
  AppSettings.cs                (beállítások mentése)
  DisplayService.cs             (kijelzők, ablak-elhelyezés)
  PlaylistService.cs            (énekrend mentése, betöltése)
  PresentationSession.cs        (közös állapot a két ablaknak)
Controls/
  FitTextControl.cs             (ablakhoz igazodó szövegrajzoló)
Views/
  MainWindow.xaml(.cs)          (kezelőablak)
  ProjectionWindow.xaml(.cs)    (vetítőablak)
```

A két ablak ugyanazt a `PresentationSession` objektumot figyeli, ezért bármelyiken történik a váltás, a másik azonnal frissül.

## Hibaelhárítás

| Tünet | Teendő |
|---|---|
| „A fájl nem érvényes UTF-8 kódolású" | Mentsd újra a fájlt UTF-8 kódolással. |
| „A fájlban nem található érvényes ének" | Ellenőrizd az elválasztókat a Beállításokban, és hogy minden ének sorszámmal kezdődik. |
| Egy ének hiányzik a listából | Az **Üzenetek megtekintése…** gomb megmondja, miért maradt ki (hiányzó vagy túl hosszú sorszám, nincs szöveg). |
| A videó nem indul | Konvertáld MP4-be (H.264 + AAC). A kezelőablak üzenetet ad a hibáról. |
| A fénykép oldalra fordítva látszik | Forgasd el a képet képszerkesztővel, a program az EXIF-tájolást nem veszi figyelembe. |
| A teljes képernyős vetítés eltakarja a kezelőablakot | Egy kijelzőnél Alt+Tab-bal válthatsz vissza. Két kijelzővel a vetítés a másikon fut. |
| A kijelzőválasztás visszaáll | Ha Windowsban átrendezed a monitorokat, a mentett választás helyett az alapértelmezettet használhatja. |

## Ismert korlátok

- Az énekrend az énekeket sorszám alapján azonosítja. Ha az énekfájlban később átszámozod az énekeket, az énekrend más éneket fog mutatni.
- Az énekrend nem tárolja az elválasztókat, ezek a program beállításai.
- Ablakos állapotban a **Teljes képernyő** gomb mindig a listában kiválasztott kijelzőt használja, akkor is, ha a vetítőablakot közben kézzel máshová húztad.
