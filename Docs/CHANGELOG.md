# Changelog — BunkerVR ("67 Seconds! VR Atom Shelter")

Wszystkie istotne zmiany w projekcie zapisujemy tutaj chronologicznie.

## [0.1.5-alyx-grab] — 2026-12-19 — System chwytania i fizycznej wagi w stylu Half-Life: Alyx (#264)

### Dodane / Zmienione
- **`Assets/BunkerVR/Scripts/XR/AlyxGrabInteractable.cs` (#265, #266, #267):**
  - Zastąpiono domyślne śledzenie `XRGrabInteractable` na wszystkich **14 prefabach** w `Assets/BunkerVR/Prefabs/Interactables/` autorskim kontrolerem PD (krytycznie tłumionym, $\zeta = 1.05$) w **układzie lokomocji gracza** (*locomotion-frame carry*): bieganie, chodzenie, obrót i teleportacja przenoszą trzymany przedmiot `1:1` z ciałem gracza bez gumowego „dolatywania po łuku”, przy jednoczesnym zachowaniu pełnych kolizji ze ścianami i wagi przy ruchu samej dłoni.
  - Wprowadzono **4 klasy wagi `AlyxWeightClass`** (wzorowane na *Half-Life: Alyx*):
    - `Light` (puszki, butelka, latarka, pieczątki): żwawe `1:1` (`20 Hz`), łatwe podrzucanie i łapanie w locie.
    - `Medium` (apteczka, maska, dziennik, gra): lekki, wyczuwalny ciężar (`13 Hz`).
    - `HeavyDraggable` (`Item_Radio`, `Item_Toolbox`): w jednej ręce wyraźnie ciążą w dół (`13 cm` zwisu + `12°` pochylenia + ograniczona siła), a po chwyceniu **drugą ręką** zyskują pełną stabilność bez zwisu i bezbłędną orientację 3-DOF (pełna rama ortonormalna bez osobliwości `180°`).
    - `TwoHandRequired` (gotowa klasa pod ciężkie beczki/skrzynie/krzesła): w jednej ręce nie da się ich unieść przeciw grawitacji (można tylko szurać/przesuwać po podłodze); dopiero dwie ręce odblokowują podnoszenie.
  - Dodano **wyślizgiwanie się z dłoni (*break distance*)** z krótką wibracją haptyczną na kontrolerach VR **wyłącznie przy fizycznym zaczepieniu o przeszkodę** (`IsCollidingWithWorld`) lub próbie uniesienia jedną ręką obiektu `TwoHandRequired` — lekkie i średnie przedmioty nigdy nie wypadają w powietrzu od gwałtownego machania.
  - Własny bufor rzutów (`65–75 ms`, ważony pikiem prędkości + obrót nadgarstka $\omega \times r$ + skalowanie masą $1.12/\sqrt{m}$).
- **`Assets/BunkerVR/Art/Materials/House/ProceduralHouseSurface.shader`:** przełączono triplanarne UV z przestrzeni świata na **przestrzeń lokalną w metrach** (niezależną od skali obiektu), dzięki czemu tekstury na ruchomych przedmiotach (`Item_Radio`, krzesła, dziennik) nie „pływają” podczas noszenia i obracania.
- **Fizyczne, przesuwalne meble w `Prototype.unity` (#275):** zamieniono 9 mebli (`DiningChair_1..4`, `BarStool_1..2`, `KidsChair_1..2`, `Armchair`) na dynamiczne `Rigidbody` + `AlyxGrabInteractable (TwoHandRequired)` oraz dodano delikatne popychanie mebli ciałem (`OnControllerColliderHit` w `VRPlayerBodyCollision.cs`) — krzesła można popychać wchodząc w nie, przesuwać po podłodze 1 ręką albo podnieść i przenieść 2 rękami.
- **`Assets/BunkerVR/Scripts/XR/AlyxVisualHandController.cs` (#265, #267):** podpięto pod `Left/Right Controller Visual` w `Prototype.unity` — zapamiętuje bazową orientację modelu kontrolera (zero odwracania przy chwycie), trzyma chwyt w `onBeforeRender` i wspomaga łapanie podrzuconych przedmiotów w locie (`0.24 m`).
- **`Assets/BunkerVR/Scripts/XR/HandFistGrab.cs` (#268) i `HandGestureTeleport.cs` (#261):** `StartManualInteraction` / `EndManualInteraction`, przestrzeń `CameraFloorOffsetObject`, ścisły filtr do `XRGrabInteractable` i blokada chwytu podczas celowania teleportem z dłoni.
- **`Assets/BunkerVR/Scripts/XR/XRSimulatorPitchHandFollower.cs`:** sterowanie obiema rękami w symulatorze PC (**LPM** = prawa ręka, **F** = lewa ręka — bez konfliktu z `Q`/`E` podnoszącym kamerę HMD!), z automatycznym wsparciem chwycenia drugą ręką ciężkiego przedmiotu trzymanego już w pierwszej.

## [0.1.4-vr-key-fixes] — 2026-12-19 — Krytyczne poprawki po testach w goglach VR (#259)

### Naprawione
- **#260 (Stała wysokość podłogi — brak wchodzenia na meble i lewitowania):** w `Prototype.unity` ustawiono `CharacterController.stepOffset = 0`, `slopeLimit = 10` oraz w `VRPlayerBodyCollision.cs` dodano twardą blokadę poziomu podłogi (`_lockedFloorY`), aktualizowaną wyłącznie przy zamierzonej teleportacji (`TeleportationProvider.locomotionEnded` / `BunkerLadderTeleporter.NotifyTeleported()`). Fizyczne kucanie i podskoki w goglach działają bez zmian.
- **#261 (Naprawiona teleportacja na kontrolerach i dodany gest dla hand trackingu):** zaktualizowano wszystkie 15 komponentów `TeleportationArea` w `Prototype.unity` na warstwę interakcji `Teleport` (`InteractionLayerMask`, bit 31) dla kontrolerów (prawa gałka do przodu → celowanie → puszczenie) oraz dodano `Assets/BunkerVR/Scripts/XR/HandGestureTeleport.cs` dla hand trackingu (lewa otwarta dłoń wnętrzem do góry celuje łukiem → szczypnięcie kciuk + wskazujący teleportuje; zero przypadkowych wywołań przy chwytaniu).
- **#262 (Wyłączone zdalne chwytanie na kontrolerach i hand trackingu):** na wszystkich 4 `NearFarInteractor` (lewy/prawy kontroler oraz lewa/prawa dłoń) wyłączono `enableFarCasting` oraz wyzerowano `CurveInteractionCaster.castDistance = 0` i `raycastMask = 0`.
- **#263 (Stopniowa, głęboko czarna winieta w ścianie):** dodano stereo-bezpieczny shader `Assets/BunkerVR/Art/Materials/House/WallFadeOverlay.shader` (`ZTest Always`, `Queue=Overlay+100`) i płynne ściemnianie w `VRPlayerBodyCollision.cs` zależne od dystansu głowy do przeszkody (`16 cm` → płynne przyciemnienie → `≤ 4 cm` pełna czerń `alpha = 1.0`).
- **#269 (Poprawki ergonomii i geometrii sceny — #270, #271, #272):**
  - Przesunięto `KidsWardrobe` w lewo (`X: -5.55..-4.05`) z dala od otwartych drzwi pokoju dzieci oraz rozdzielono pionowo `StorageFootlocker` i `FootlockerTrim` w bunkrze (zero Z-fightingu).
  - Lekko poszerzono wszystkie 5 przejść drzwiowych domu z `1.10 m` do `1.24 m` (+14 cm) wraz z futrynami i skrzydłami drzwi.
  - Przesunięto 17 przedmiotów na stołach, blatach, wyspie, komodach i biurkach bliżej przednich krawędzi, aby nie trzeba było się głęboko pochylać w VR.

## [0.1.3-bunker-greybox] — 2026-12-17 — Podziemny bunkier (Faza 2) pod włazem salonu (#255)

### Dodane / Zmienione
- `Assets/BunkerVR/Scenes/Prototype.unity` — zbudowano podziemny schron atomowy (`UndergroundBunker`, wydłużony `8.2 m × 5.4 m × 2.7 m` wysokości, podłoga na `y = -4.20 m`) bezpośrednio pod włazem w salonie, z bezkolizyjnym (zero Z-fighting) szybem, stalowym kołnierzem sufitowym, drabiną sięgającą od salonu na samo dno bunkra oraz strefą zrzutu (`HatchDropZonePad`):
  - **Puste regały na zapasy** (`02_Supply_Shelves` przy ścianie wschodniej — 2 szerokie regały gotowe na przedmioty zrzucone z góry, bez darmowych zapasów na start).
  - **Biurko przetrwania** (`03_Survival_Desk_And_Diary`) z wydzieloną matą i gniazdem anteny pod radio przyniesione z domu, otwartym dziennikiem, poduszką z tuszem, dwoma fizycznymi pieczątkami (`Item_Stamp_YES`, `Item_Stamp_NO`), packą na karaluchy (`Item_FlySwatter`), lampką biurkową i tablicą z kalendarzem.
  - **Strefa spania i zwierzaka** (`04_Bed_And_DayEnd`, `05_Pet_Corner`) — prycza z zagłówkiem i poduszką przy ścianie zachodniej, skrzynka nocna, ścienny włącznik końca dnia w zasięgu ręki, legowisko i miski dla zwierzaka oraz skrzynia.
  - **Wygląd i media schronu** (`01_Bunker_Shell`, `06_Utilities_And_CockroachZone`) — żelbetowe ściany z ciemniejszą lamperią, 4 stalowe żebra konstrukcyjne, rury i kanał wentylacyjny z jednostką filtracji powietrza, 2 beczki z wodą, skrzynka bezpieczników, kratka odpływowa pod karaluchy i 3 ciepłe lampy sufitowe.
- `Assets/BunkerVR/Art/Materials/Bunker/` — lekkie materiały proceduralne dla schronu (0 plików PNG).
- `Assets/BunkerVR/Prefabs/Interactables/` — dodano 3 nowe prefaby do podnoszenia: `Item_Stamp_YES.prefab`, `Item_Stamp_NO.prefab`, `Item_FlySwatter.prefab`.
- `Assets/BunkerVR/Scripts/Bunker/BunkerLadderTeleporter.cs` — dodano dwukierunkową teleportację testową między salonem a bunkrem (`HatchTeleport_GoDown` nad włazem w salonie i `LadderTeleport_GoUp` przy drabinie na dole): stanie w strefie przez `3 s` przenosi gracza na dół lub z powrotem na górę (z zabezpieczeniem przed natychmiastowym powrotem i resetem kolizji `VRPlayerBodyCollision.NotifyTeleported()`).

## [0.1.2-house-greybox] — 2026-12-16 — Greybox domu amerykańskiego + ukryty właz do schronu

### Dodane / Zmienione
- `Assets/BunkerVR/Scenes/Prototype.unity` — zbudowano kompletny greybox (same meshe bez materiałów) parterowego domu w amerykańskim stylu dla 4-osobowej rodziny (`14m × 10m`, wysokość sufitu `2.8m`, skala pod gracza `1.8m` / oczy `1.68m`) pod hierarchią `HouseGreybox`:
  - **Salon z ukrytym włazem do schronu** (wycięcie w podłodze `1.4m × 1.4m`, szyb `2.2m` w dół z drabiną, otwarta klapa na zawiasach i zwinięty dywan obok, kanapa, fotel, szafka RTV z TV, regał).
  - **Kuchnia i jadalnia** (blaty w kształcie L, zlew pod oknem, kuchenka z okapem, górne szafki, lodówka, regał spiżarniany, wyspa kuchenna ze stołkami, stół dla 4 osób, kredens, wyjście na taras).
  - **Sypialnia rodziców** (duże łóżko, 2 szafki nocne, szafa, komoda, półki), **pokój dwójki dzieci** (2 łóżka, 2 biurka z krzesłami, półki, szafa), **łazienka** (wanna z prysznicem, toaleta, szafka z umywalką i lustrem, regał), **korytarz / wiatrołap** (ławka na buty, półka, konsola).
  - **Zewnątrz**: ganek frontowy ze schodkami, kolumnami i zadaszeniem, tylny taras, ogród (`24m × 20m`) otoczony wysokim płotem `2.2m` z furtką, szopka ogrodowa, stół piknikowy, grządki, proste drzewa i żywopłoty.
  - Dostosowano `XR Origin Hands (XR Rig)` do wzrostu `1.8m` (`CameraYOffset = 1.68`, `CharacterController.height = 1.80`), przeniesiono `TestGrabStation` na tylny taras i dodano `TeleportationArea` na wszystkich powierzchniach podłogi, ganku, tarasu i ogrodu.
- **Poprawki poruszania, kolizji, cieni i lekkie materiały proceduralne:**
  - `Assets/Settings/Project Configuration/{Performance,Quality} URP Config.asset` — zwiększono `shadowDistance` z `2.5m` do `35m` (`2` kaskady) oraz włączono `Additional Lights = PerPixel (4)`, co usunęło artefakt „cienia podążającego za graczem” i uruchomiło oświetlenie sufitowe w pokojach.
  - `Assets/BunkerVR/Scripts/Player/VRPlayerBodyCollision.cs` — dodano skrypt synchronizujący `CharacterController` z pozycją głowy gracza i blokujący przechodzenie przez ściany/meble (zarówno w VR, jak i w symulatorze PC); zwiększono `DynamicMoveProvider.moveSpeed` z `2.5` do `4.2 m/s`.
  - `Assets/BunkerVR/Art/Materials/House/ProceduralHouseSurface.shader` + 21 lekkich materiałów `.mat` (0 plików PNG / tekstur, proceduralny wzór triplanarny w przestrzeni świata: deski, siding, gont, tynk, płytki, beton, trawa, metal, tkaniny) nałożonych na cały dom i ogród.
- **Prefaby przedmiotów do zbierania (`Assets/BunkerVR/Prefabs/Interactables/`):**
  - Utworzono 11 prefabów z `XRGrabInteractable` (`VelocityTracking`, `useDynamicAttach`), realistyczną masą, tłumieniem i wspólnym `PhysMat_SupplyItem.physicsMaterial`: `Item_CannedFood`, `Item_WaterBottle`, `Item_FirstAidKit`, `Item_Radio`, `Item_Flashlight`, `Item_GasMask`, `Item_BugSpray`, `Item_BoardGame`, `Item_BatteryPack`, `Item_Toolbox`, `Item_Diary`.
  - Rozmieszczono 26 instancji przedmiotów logicznie po wszystkich pokojach w `Prototype.unity` (`HouseGreybox/09_Supply_Items`).
  - Zwiększono `m_AdditionalLightsPerObjectLimit` do `8` (usunięcie przeskakiwania jasności na podłodze), wyeliminowano Z-fighting przy włazie do schronu oraz zwiększono prędkość chodzenia w symulatorze PC (`m_BodyTranslateMultiplier = 16`).
- **Bliski zasięg chwytania (#221):** wyłączono `enableFarCasting` na wszystkich 4 `NearFarInteractor` (lewy/prawy kontroler oraz lewa/prawa dłoń) i ustawiono promień chwytu `SphereInteractionCaster.castRadius = 0.09 m`, dzięki czemu przedmioty trzeba fizycznie chwytać z bliska (teleportacja i poke działają bez zmian).
- **Częstotliwość fizyki pod VR (#220):** zmieniono `Fixed Timestep` w `ProjectSettings/TimeManager.asset` z `0.02 s` (`50 Hz`) na `0.011111 s` (`90 Hz`, pod odświeżanie Meta Quest 3) oraz `Maximum Allowed Timestep` z `0.333 s` na `0.1 s` dla płynnego trzymania i rzucania przedmiotów bez szarpania.
- **Poprawki ergonomii w symulatorze PC i oczyszczenie sceny:** usunięto tymczasową platformę `TestGrabStation` z `Prototype.unity`, dodano `GrabHoverHighlight.cs` (złociste podświetlenie przedmiotów w zasięgu chwytu + zerowanie tłumienia `Rigidbody` na czas trzymania), zbalansowano `VelocityTracking` (`smooth = 24`, `tighten = 1`, `useDynamicAttach = false`), dodano `XRSimulatorPitchHandFollower.cs` (śledzenie pochylenia kamery, kółko myszy do zasięgu, chwyt pod LPM i kucanie pod `Left Ctrl` w symulatorze PC) oraz ulepszono `VRPlayerBodyCollision.cs` o twardą depenetrację bez odbicia i ściemnianie ekranu przy włożeniu głowy w ścianę (styl *Half-Life: Alyx*).

## [0.1.1-xr-fix] — 2026-11-22 — Automatyczne przełączanie VR (Meta Quest Link) vs Symulator PC

### Dodane
- `Assets/BunkerVR/Scripts/XR/XRSimulatorAutoBootstrapper.cs` + `XRSimulatorConfig.cs` (`Assets/BunkerVR/Data/Resources/XRSimulatorConfig.asset`) — automatycznie wykrywa przy starcie, czy aktywny jest prawdziwy headset VR (OpenXR / `XRDisplaySubsystem` / `XRHMD`). Jeśli headset jest podłączony, nie uruchamia symulatora (i usuwa ewentualne instancje); jeśli brak headsetu na PC, automatycznie uruchamia `XR Interaction Simulator`.
- `Assets/BunkerVR/Scripts/XR/Editor/OpenXRMetaRuntimeAutoSelector.cs` — na komputerach z zainstalowanym Meta Quest Link (Oculus OpenXR) automatycznie preferuje runtime Oculus w trybie Play w Edytorze zamiast `System Default` / `SteamVR`.

### Zmienione / Naprawione
- `Assets/XRI/Settings/Resources/XRDeviceSimulatorSettings.asset` — wyłączono `m_AutomaticallyInstantiateSimulatorPrefab`, ponieważ domyślny loader XRI uruchamiał symulator bezwarunkowo również przy podłączonych goglach (co usuwało prawdziwe HMD przez `SimulatedDeviceLifecycleManager.removeOtherHMDDevices` i blokowało ruch głowy/kontrolerów).
- `Assets/XR/Settings/OpenXRPackageSettings.asset` (Standalone) — zmieniono `renderMode` z `MultiPass` na `SinglePassInstanced` oraz włączono profil `MetaQuestTouchProControllerProfile` (obok `OculusTouchControllerProfile` i `MetaQuestTouchPlusControllerProfile`).
- `Assets/BunkerVR/Scenes/Prototype.unity` — ustawiono `XROrigin.RequestedTrackingOriginMode = Floor` (`CameraYOffset = 1.6`), poprawiono `CharacterController` (`height = 1.6`, `center = (0, 0.88, 0)`, `radius = 0.2`, `skinWidth = 0.08`) oraz zamieniono cienki `MeshCollider` na `Plane` na pełny `BoxCollider` (`center = (0, -0.5, 0)`, `size = (10, 1, 10)`), aby gracz nie zapadał się pod podłogę.

## [0.1.0-init] — 2026-11-13 — Inicjalizacja i oczyszczenie workspace'u

### Dodane
- Struktura projektu pod grę w `Assets/BunkerVR/` (`Art/`, `Audio/`, `Data/`, `Prefabs/`, `Scenes/`, `Scripts/`).
- Scena startowa `Assets/BunkerVR/Scenes/Prototype.unity` oraz wspólny prefab stanowiska testowego `Assets/BunkerVR/Prefabs/Environment/TestGrabStation.prefab` (stół + `GrabCube`, `GrabSphere`, `GrabCylinder` z `XRGrabInteractable`) dodane także do wszystkich scen `Sandbox/`.
- Prywatne sceny testowe dla całego zespołu: `Assets/BunkerVR/Scenes/Sandbox/{Quba,Milosz,Mikolaj,Dominika}.unity`.
- Przeniesione z zachowaniem GUID przydatne skrypty XR do `Assets/BunkerVR/Scripts/XR/` (`XRKnob`, `BooleanToggleVisualsController`, `RayAttachModifier`, `XRPokeFollowAffordanceFill`, `AnchorVisuals`).
- Zaimportowano `XR Interaction Simulator` (`Assets/Samples/XR Interaction Toolkit/3.7.0/XR Interaction Simulator/`) oraz włączono jego automatyczne uruchamianie w trybie Play w Edytorze (`Assets/XRI/Settings/Resources/XRDeviceSimulatorSettings.asset`) do testowania bez gogli VR; zaktualizowano sample `HandVisualizer` do `1.10.0`.
- Konfiguracja Git dla Unity: zaktualizowany `.gitignore`, dodany `.gitattributes` (Git LFS dla zasobów binarnych z `-text -eol` po regule EOL, `UnityYAMLMerge` dla `.unity`/`.prefab`/`.mat`/`.asset`).
- Konfiguracja dla agentów AI i IDE: `AGENTS.md`, `.agents/` (reguły Antigravity + skill `bunker-vr-workflow` + wybrane skille Unity), `.codex/config.toml`, `.vscode/` (`settings.json`, `mcp.json`, `extensions.json`, `launch.json`).
- Dokumentacja zespołowa w `/Docs/` (`README.md` z linkiem do GDD, `PIERWSZY_START.md`, `GIT_WORKFLOW.md`, `ARCHITEKTURA_I_SCENY.md`, `CHANGELOG.md`) oraz `CONTRIBUTING.md`.

### Zmienione / Oczyszczone
- Zmieniono `PlayerSettings.productName` z `_tmp` na `BunkerVR`, `companyName` na `Bunker-Game-VR` oraz `applicationIdentifier` (Android / Standalone / iOS / VisionOS) na `com.BunkerGameVR.BunkerVR`.
- Zaktualizowano `EditorBuildSettings` na `Assets/BunkerVR/Scenes/Prototype.unity`.
- Usunięto zbędne pakiety z `Packages/manifest.json`: `com.unity.learn.iet-framework`, `com.unity.cinemachine`, `com.unity.ide.rider`, `com.unity.xr.androidxr-openxr`.
- Usunięto śmieci z szablonu VR Template (~70 MB): `Assets/VRTemplateAssets/`, `Assets/Scenes/` (`SampleScene` + lightmapy), `HandsDemoScene`, `SampleScene.scenetemplate`, osierocony plik `bunkerVR.slnx`.
