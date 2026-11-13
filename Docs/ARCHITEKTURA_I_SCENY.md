# Architektura projektu i organizacja scen (BunkerVR)

Dokument opisuje strukturę folderów i zasady porządku w projekcie Unity dla gry **"67 Seconds! VR Atom Shelter"**.

---

## 1. Struktura folderów w `Assets/`

Cała nasza praca zespołowa trafia **wyłącznie do `Assets/BunkerVR/`**. Pozostałe foldery w `Assets/` to konfiguracja silnika i bazowe paczki XR:

```text
Assets/
├── BunkerVR/                  <-- NASZA GRA (tu pracujemy!)
│   ├── Art/
│   │   ├── Materials/         # Materiały URP
│   │   ├── Models/            # Modele 3D (.fbx, .glb, .obj - przez Git LFS)
│   │   └── Textures/          # Tekstury (.png, .tif - przez Git LFS)
│   ├── Audio/                 # Efekty dźwiękowe i muzyka (syrena, radio, kroki)
│   ├── Data/                  # ScriptableObjects (np. dane przedmiotów, zdarzeń losowych)
│   ├── Prefabs/               # GOTOWE KLOCKI DO SCEN (najważniejszy folder!)
│   │   ├── Environment/       # Elementy domu i schronu (półki, drzwi sejfu, łóżko)
│   │   ├── Interactables/     # Przedmioty z GDD (konserwa, woda, radio, dziennik, latarka)
│   │   ├── UI/                # Zegarek na rękę, przyciski
│   │   └── XR/                # Konfiguracja ręki / uprawnień VR
│   ├── Scenes/
│   │   ├── Prototype.unity    # Wspólna scena testowa na start (stół + obiekty + teleport)
│   │   └── Sandbox/           # Prywatne sceny do testów bez konfliktów:
│   │       ├── Dominika.unity
│   │       ├── Mikolaj.unity
│   │       ├── Milosz.unity
│   │       └── Quba.unity
│   └── Scripts/               # Skrypty C#
│       ├── Bunker/            # Mechaniki Fazy 2 (dni, zdarzenia, radio, dziennik, stres)
│       ├── Player/            # Statystyki gracza, zegarek na lewej ręce, plecak
│       ├── Scavenging/        # Mechaniki Fazy 1 (timer 60s, wrzucanie za ramię)
│       ├── UI/                # Skrypty interfejsu
│       └── XR/                # Wspólne komponenty VR (m.in. XRKnob, RayAttachModifier)
├── Samples/                   # Baza XR Interaction Toolkit + XR Hands (nie modyfikować bez potrzeby)
├── Settings/                  # Profile URP i presety jakości (PC / Android)
├── TextMesh Pro/              # Zasoby TMP
└── XR/                        # Ustawienia OpenXR i loaderów VR
```

---

## 2. Podział mechanik według GDD (wskazówka do zadań)

1. **Faza 1 — Szabrowanie w domu (60 sekund)**:
   - Parterowy dom + piwnica z wejściem do schronu.
   - Chwytanie przedmiotów fizycznie (`XRGrabInteractable`) i wrzucanie za ramię do plecaka (trigger/socket za plecami + limit pojemności).
   - Wyjąca syrena, odliczanie czasu, przejście do bunkra lub przegrana.
2. **Faza 2 — Przetrwanie w schronie (stacjonarna)**:
   - Zebrane przedmioty trafiają na półki w ciasnym bunkrze.
   - Zegarek na lewej ręce (głód, pragnienie, stres).
   - Interakcje: otwieranie i jedzenie konserw (przybliżenie do głowy/ust), radio z pokrętłem (`XRKnob`), papierowy dziennik z fizyczną pieczątką **TAK / NIE**, latarka, gaśnica, piłka, zwierzak (pies/kot — głaskanie zmniejsza stres), karaluchy do zbicia klapkiem, łóżko/włącznik światła kończące dzień.
   - Cel: przetrwać 10 dni (lub docelową liczbę dni z balansu gry) z losowymi zdarzeniami.

---

## 3. Zasady pracy z Prefabami i `.meta`

- **Zasada Prefaba**: Jeśli robisz np. konserwę albo radio, zrób z tego Prefab w `Assets/BunkerVR/Prefabs/Interactables/`. Przetestuj go u siebie w `Sandbox/<TwojeImie>.unity`. Dzięki temu przeniesienie go potem na główną scenę bunkra trwa 5 sekund i nie robi konfliktów.
- **Przenoszenie i usuwanie plików**: Zawsze przenoś i usuwaj zasoby **w oknie Project wewnątrz Unity** (nigdy ręcznie w Eksploratorze Windows), żeby nie rozjechały się pliki `.meta` i referencje GUID.
- **Zapisywanie zmian**: Przed zamknięciem Unity lub commitem naciśnij `Ctrl+S` (zapis sceny) oraz `File -> Save Project`.

---

## 4. Praca z agentem AI (`agy` / `codex`)

W rootcie projektu jest plik `AGENTS.md` oraz konfiguracja `.agents/` i `.codex/`. Agenty mają zapisane:
- używanie aktualnej dokumentacji przez **Context7 MCP**,
- łączenie się z otwartym Edytorem Unity przez **Unity CLI / MCP** (`com.unity.pipeline`),
- oszczędne czytanie plików (wyszukiwanie przed czytaniem, brak czytania `Library/` i wielkich plików `.unity`),
- zakaz samodzielnego commitowania/pushowania i budowania `.exe`/`.apk` bez pozwolenia.
