# Pierwszy start — konfiguracja stanowiska (krok po kroku)

Ten poradnik jest dla każdego członka zespołu (Quba, Miłosz, Mikołaj, Dominika). Wykonaj kroki po kolei przy pierwszym uruchomieniu projektu na swoim komputerze.

---

## 1. Co musisz zainstalować

1. **Git** (z włączonym **Git LFS**):
   - Pobierz [Git for Windows](https://git-scm.com/download/win) (domyślne opcje podczas instalacji są OK, **upewnij się, że zaznaczony jest Git LFS**).
   - Opcjonalnie dla wygody: [GitHub Desktop](https://desktop.github.com/) (jeśli wolisz klikać zamiast pisać komendy w terminalu).
2. **Unity Hub + dokładna wersja Unity `6000.7.0b9`**:
   - Zainstaluj [Unity Hub](https://unity.com/download).
   - Zainstaluj wersję **dokładnie `6000.7.0b9`** (wszyscy musimy mieć tę samą wersję, żeby Unity nie przerabiało plików scen przy każdym otwarciu!). Podczas instalacji odznacz wszystkie `Add modules`.
   - Jeśli będziemy budować bezpośrednio na gogle Meta Quest (`.apk`), doinstaluj w Unity Hub moduł **Android Build Support** (wraz z SDK, NDK i OpenJDK).
3. **Visual Studio Code (VS Code)**:
   - Pobierz [VS Code](https://code.visualstudio.com/).
   - Po otwarciu folderu projektu w VS Code kliknij **"Install"** przy rekomendowanym rozszerzeniu **Unity** (`visualstudiotoolsforunity.vstuc`) — wyskoczy w prawym dolnym rogu.
4. *(Opcjonalnie, jeśli pracujesz z agentem AI — Antigravity `agy` lub Codex)*:
   - Zainstaluj **Unity CLI** w PowerShellu:
     ```powershell
     irm https://unity.com/install.ps1 | iex
     ```
   - Po instalacji otwórz nowy terminal i sprawdź `unity --version`.

---

## 2. Klonowanie repozytorium, Git LFS i UnityYAMLMerge

Otwórz terminal (PowerShell lub Git Bash) w folderze, w którym trzymasz projekty (np. `Documents\GitHub`):

```bash
git clone https://github.com/Bunker-Game-VR/bunker-vr-game.git
cd bunker-vr-game
git lfs install --local
git lfs pull
```

> **Dlaczego `git lfs install --local`?**
> Duże pliki binarne (tekstury `.png`, modele `.fbx`, dźwięki `.wav`/`.mp3`) są trzymane przez Git LFS, żeby repozytorium nie ważyło gigabajtów. Ta jedna komenda po sklonowaniu sprawia, że Git poprawnie pobiera i wysyła obrazy/modele.

### Jednorazowa konfiguracja UnityYAMLMerge (SmartMerge)
Plik `.gitattributes` wskazuje narzędzie `unityyamlmerge` dla scen i prefabów, ale jego lokalną ścieżkę trzeba zapisać w `.git/config` na każdym komputerze po sklonowaniu:

- **Jeśli masz zainstalowane Unity CLI** (najprościej — samo wykryje ścieżkę do `6000.7.0b9`):
  ```bash
  unity vcs merge-setup
  ```
- **Jeśli nie instalujesz Unity CLI** (wpisz ścieżkę do swojego `UnityYAMLMerge.exe` — poniżej domyślna lokalizacja Unity Hub na Windowsie; jeśli masz Unity na innym dysku niż `C:`, podmień literę dysku):
  ```bash
  git config --local merge.unityyamlmerge.name "Unity SmartMerge (UnityYAMLMerge)"
  git config --local merge.unityyamlmerge.driver "'C:/Program Files/Unity/Hub/Editor/6000.7.0b9/Editor/Data/Tools/UnityYAMLMerge.exe' merge -h -p --force --fallback none %O %B %A %A"
  git config --local merge.unityyamlmerge.recursive binary
  git config --local mergetool.unityyamlmerge.cmd "'C:/Program Files/Unity/Hub/Editor/6000.7.0b9/Editor/Data/Tools/UnityYAMLMerge.exe' merge -p \"\$BASE\" \"\$REMOTE\" \"\$LOCAL\" \"\$MERGED\""
  git config --local mergetool.unityyamlmerge.trustExitCode false
  git config --local merge.tool unityyamlmerge
  ```
- **Sprawdzenie**: wpisz `git config --get merge.unityyamlmerge.driver` — powinna wyświetlić się ścieżka do `UnityYAMLMerge.exe`.

---

## 3. Otwieranie projektu w Unity

1. W **Unity Hub** kliknij **Add -> Add project from disk** i wskaż folder `bunker-vr-game`.
2. Uruchom projekt wersją `6000.7.0b9`.
   *(Pierwsze otwarcie potrwa kilka minut — Unity buduje lokalny cache w folderze `Library/`, który jest ignorowany przez Gita).*
3. W oknie **Project** w Unity przejdź do `Assets/BunkerVR/Scenes/`:
   - **`Prototype.unity`** — główna scena testowa (podłoga z teleportacją, stół i proste obiekty do podnoszenia).
   - **`Sandbox/<TwojeImie>.unity`** — **Twoja prywatna scena** (`Quba.unity`, `Milosz.unity`, `Mikolaj.unity`, `Dominika.unity`), w której możesz testować wszystko bez ryzyka, że popsujesz pracę innych.
4. Wciśnij przycisk **Play** w Unity (lub ustaw w `Edit -> Preferences -> External Tools` edytor na **Visual Studio Code**).

---

## 4. Testowanie w domu bez gogli VR

Ponieważ gogle VR mamy raz w tygodniu na zajęciach:

- **XR Interaction Simulator**: Symulator VR do pracy myszką i klawiaturą jest już **zaimportowany i włączony automatycznie** w trybie Play w Edytorze (`Assets/XRI/Settings/Resources/XRDeviceSimulatorSettings.asset`). Wystarczy kliknąć **Play** na scenie `Prototype.unity` lub w swoim Sandboxie — nakładka symulatora pokaże na ekranie aktualne skróty klawiszowe do poruszania kamerą i kontrolerami (w tym przełączanie między trybem kamery a lewą/prawą ręką oraz chwytanie obiektów). Możesz go w razie potrzeby wyłączyć lub dostosować w `Edit -> Project Settings -> XR Plug-in Management -> XR Interaction Toolkit`.
- **Własna logika**: Wszelkie mechaniki (zegarek, dziennik, radio, liczniki zasobów, zdarzenia losowe) można wygodnie testować w Edytorze Unity przed wgraniem na headset.
