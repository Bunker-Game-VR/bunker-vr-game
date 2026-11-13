# Git Workflow — jak pracować bezpiecznie ("debiloodpornie")

Repozytorium jest **publiczne**, ale pushować mogą tylko członkowie organizacji `Bunker-Game-VR`.  
Gałąź **`main`** to nasza **wersja produkcyjna (pokazowa na zajęcia)** i jest chroniona przez GitHub Ruleset (`Ochrona main`).

---

## 1. Jak działa ochrona `main`?

- **Miłosz, Mikołaj, Dominika**:
  - Nie możecie pushować bezpośrednio na `main` (GitHub zablokuje push).
  - Nie możecie skasować `main` ani zrobić force-pusha.
  - Każda Wasza zmiana trafia na `main` przez **Pull Request (PR)** na GitHubie.
  - **Nie trzeba czekać na cross-review** — wymagana liczba akceptacji (approvals) wynosi `0`, więc po utworzeniu PR można go od razu zmergować (lub poprosić Qubę o rzut oka).
  - Po zmergowaniu PR gałąź tymczasowa jest **automatycznie usuwana** przez GitHuba.
- **Quba (Admin)**:
  - Ma uprawnienia bypass na rulesecie (może wrzucać drobne poprawki i konfigurację bezpośrednio na `main`, choć przy większych funkcjach również warto robić branch + PR).

---

## 2. Codzienny schemat pracy (5 prostych kroków)

### Krok 1: Zanim zaczniesz — zaktualizuj swój `main`
**WAŻNE:** Przed każdym przełączeniem brancha (`git switch`) lub pobieraniem zmian (`git pull`) **zapisz pracę w Unity (`Ctrl+S`) i zamknij Unity Editor**, żeby otwarte w pamięci sceny i zasoby nie rozjechały się ze stanem na dysku!

```bash
git switch main
git pull
```

*(Lub jeśli używasz Unity CLI: `unity vcs sync` — samo pilnuje, czy Unity jest zamknięte i pobiera pliki LFS).*

### Krok 2: Stwórz własnego brancha pod konkretne zadanie
Nazwa brancha powinna mówić **kto** i **co** robi, np.:
- `feature/milosz-radio`
- `feature/dominika-modele-kuchnia`
- `fix/mikolaj-plecak-kolizje`

```bash
git switch -c feature/milosz-radio
```

*(W GitHub Desktop: kliknij `Current Branch` -> `New Branch`, upewnij się, że bazuje na `main`).*

### Krok 3: Pracuj w Unity na swojej scenie / Prefabach
- Eksperymentuj w `Assets/BunkerVR/Scenes/Sandbox/<TwojeImie>.unity`.
- Nowe obiekty/mechaniki zapisuj jako **Prefaby** w `Assets/BunkerVR/Prefabs/`.
- Zanim zrobisz commit, wciśnij **`Ctrl+S`** w Unity (zapisuje scenę i prefaby na dysk!).

### Krok 4: Sprawdź, co zmieniłeś i zrób commit
```bash
git status
```
Sprawdź, czy **nie ma tam śmieci** ani brakujących plików `.meta`!
> **Złota zasada Unity + Git:** Każdy plik i folder w `Assets/` ma swój plik `.meta`. Jeśli dodajesz lub przenosisz coś w `Assets/`, **zawsze commituj plik razem z jego `.meta`** (i przenoś pliki wewnątrz okna Project w Unity, a nie w Eksploratorze Windows!).

```bash
git add .
git commit -m "Dodano prototyp radia z pokretlem XRKnob"
git push -u origin feature/milosz-radio
```

### Krok 5: Otwórz Pull Request na GitHubie i zmerguj
1. Wejdź na GitHuba repozytorium -> pojawi się żółty przycisk **Compare & pull request**.
2. Napisz krótko po polsku, co dodałeś (np. *"Prefab radia + test na scenie Milosz.unity"*).
3. Kliknij **Create pull request**.
4. Jeśli nie ma konfliktów, kliknij **Merge pull request** (branch zniknie automatycznie).
5. Lokalnie wróć na `main` i pobierz zmiany:
   ```bash
   git switch main
   git pull
   ```

---

## 3. Co jeśli pojawi się konflikt w scenie (`.unity`) lub prefabie?

1. **Najlepsza obrona to unikanie konfliktów**:
   - Każdy ma swoją scenę w `Assets/BunkerVR/Scenes/Sandbox/`.
   - Wspólną scenę gry (`Prototype.unity`, docelowo `House.unity` / `Bunker.unity`) edytuje **tylko jedna osoba na raz** (piszemy na czacie: *"biorę scenę bunkra na 30 min"*).
2. Jeśli jednak dwie osoby zmieniły ten sam plik `.unity` lub `.prefab`, projekt ma skonfigurowane narzędzie **UnityYAMLMerge** (`unity vcs merge-setup`), które potrafi automatycznie scalać sceny Unity. W razie problemu z konfliktem — nie zgaduj w ciemno, napisz do Quby lub użyj `unity vcs conflicts` / `unity vcs explain <plik>`.

---

## 4. Publikowanie buildów (GitHub Releases)

- **Nigdy nie wrzucaj plików `.apk`, `.exe` ani folderów `Builds/` do commitów w Gicie!** (`.gitignore` zresztą je blokuje).
- Gotowe paczki na testy / oddanie etapu pakujemy w `.zip` (dla `.exe` razem z folderem `*_Data`) lub jako `.apk` i wrzucamy w zakładce **Releases** na GitHubie z tagiem wersji (np. `v0.1-prototyp-zajecia3`).
