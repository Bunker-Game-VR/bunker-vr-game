# Współpraca w projekcie BunkerVR ("67 Seconds! VR Atom Shelter")

Witaj w repozytorium naszego projektu na studia!  
Zanim zrobisz pierwszą zmianę, przeczytaj krótkie poradniki w folderze `/Docs`:

1. **[Docs/PIERWSZY_START.md](Docs/PIERWSZY_START.md)** — jak zainstalować Unity, Git LFS, VS Code i otworzyć swoją scenę.
2. **[Docs/GIT_WORKFLOW.md](Docs/GIT_WORKFLOW.md)** — jak pracować na branchach i Pull Requestach bez zepsucia `main` ani cudzej pracy.
3. **[Docs/ARCHITEKTURA_I_SCENY.md](Docs/ARCHITEKTURA_I_SCENY.md)** — gdzie wrzucać skrypty, modele i prefaby oraz jak dzielimy się scenami.
4. **[Docs/CHANGELOG.md](Docs/CHANGELOG.md)** — dziennik zmian projektu.

## Najważniejsze 3 zasady (TL;DR)

- **Nie pracujesz bezpośrednio na `main`** — twórz własnego brancha (np. `feature/milosz-radio`) i otwieraj Pull Request na GitHubie.
- **Testuj na swojej scenie** (`Assets/BunkerVR/Scenes/Sandbox/<TwojeImie>.unity`) — nie edytuj cudzej sceny ani wspólnej sceny bez dogadania na czacie zespołu.
- **Wszystko rób jako Prefaby** w `Assets/BunkerVR/Prefabs/` — wtedy każdy może pracować równolegle bez konfliktów w plikach `.unity`.
