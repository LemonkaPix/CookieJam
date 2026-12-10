# Dokumentacja Developerska — Środowisko 2.5D HD-2D Voxel (`2.5D_Template`)

Paczka `Assets/Packages/2.5D_Template` dostarcza kompletny, gotowy do rozbudowy fundament gry w estetyce **HD-2D / Diorama 2.5D** (inspirowanej *The Ballad of Bellum* oraz *Octopath Traveler*), oparty na **Unity 6 (`6000.7`) + Universal Render Pipeline (URP 17.7 Forward+)**.

---

## 1. Złota Zasada Skali i Pikseli (Texel Density)

Cały świat opiera się na rygorystycznej spójności rozdzielczości pixel-artu z metryką 3D Unity:

| Parametr | Wartość | Znaczenie |
| :--- | :--- | :--- |
| **Pixels Per Unit (PPU)** | **`16`** | `16 pikseli = 1.0 jednostka świata (1 metr)` |
| **Pełny blok Voxel** | `1.0 × 1.0 × 1.0 m` | Pokryty kafelkiem `16 × 16 px` z `VoxelPixelAtlas.png` |
| **Schodek Voxel (`StoneStairLower`)** | `1.0 × 0.5 × 1.0 m` | Pół-blok (`0.5 m`), na który gracz wchodzi płynnie (`stepOffset = 0.56`) |
| **Postać (`16x32`)** | Komórka `48 × 48 px` | Sylwetka ~`16 × 25 px` (`1.0 × 1.56 m`), Pivot **`Bottom-Center (0.5, 0.0)`** |
| **Filtrowanie wszystkich tekstur** | `FilterMode.Point` | Brak rozmycia (`Uncompressed`, `MipMaps = Off`) |

> **Ważne przy dodawaniu nowych grafik:** Każdy nowy sprite obiektu świata (drzewo, krzak, skrzynia, NPC, wróg) importuj z `Pixels Per Unit = 16`, `Filter Mode = Point`, `Compression = None` oraz `Pivot = Custom (0.5, 0.0)` (środek u podstawy obiektu). Dzięki temu obiekt idealnie stoi na powierzchni voxela `Y` oraz poprawnie ugina się na wietrze od ziemi w górę.

---

## 2. Szybki Start i Sterowanie

1. Otwórz scenę pokazową:
   `Assets/Packages/2.5D_Template/Scenes/HD2D_VoxelShowcase.unity`
2. Naciśnij **Play** w edytorze Unity:
   - **`W A S D` / Strzałki / Lewy analog** — Ruch w 8 kierunkach względem kamery.
   - **`Left Shift`** — Bieg (`Run`).
   - **`Space`** — Skok (pozwala wskakiwać na pełne klify voxeli o wysokości `1.0 m`).
   - **`LPM` / `J` / `Enter`** — Cios (`Punch`): uderza pobliskie obiekty implementujące `IHittable25D` (krzaki szeleszczą i gubią liście, kamienne pochodnie wyrzucają fizyczne iskry 3D odbijające się od schodów i terenu!).
   - **`E` / `F`** — Interakcja (`Interact`).

### Przebudowa całej paczki jednym kliknięciem
W górnym menu Unity dostępny jest kreator:
- **`Tools -> 2.5D Template -> Build Complete Package & Showcase Scene`** — automatycznie tnie arkusze animacji, generuje klipy `.anim` i `AnimatorController`, odświeża tekstury, materiały, profil Post-Processingu, prefaby oraz scenę pokazową.
- **`Tools -> 2.5D Template -> 1. Slice Character Sprite Sheets (48x48 @ 16 PPU)`** — samo ponowne pocięcie arkuszy postaci.

---

## 3. Edycja Terenu Voxelowego (`VoxelTerrain`)

Teren nie jest płaską płaszczyzną, lecz pełnoprawną siatką 3D (`VoxelTerrain.cs`) z:
- **Cullingiem niewidocznych ścian** (generowane są wyłącznie ściany widoczne na styku z powietrzem/wodą),
- **4-narożnikowym Voxel Ambient Occlusion (Vertex AO)** zapisywanym w kanale alfa koloru wierzchołka (`vertexColor.a`),
- **Automatycznym `MeshCollider`** zsynchronizowanym z geometrią (woda jest pomijana w kolizji fizycznej).

### Malowanie Voxeli na żywo w SceneView
1. Zaznacz obiekt `VoxelTerrain_25D` w hierarchii sceny.
2. W Inspectorze włącz **`Enable Scene Brush`** i wybierz typ bloku (`Brush Block`, np. `Grass`, `Stone`, `StoneBrick`, `StoneStairLower`, `CobblePath`, `Water`, `MossyCliff`).
3. W oknie **SceneView**:
   - **`Shift + LPM`** — stawia wybrany voxel na wskazanej ścianie.
   - **`Ctrl + LPM`** — usuwa wskazany voxel.

### Edycja z poziomu kodu C#
```csharp
using Template25D.Voxel;

// Odczyt i zapis pojedynczego voxela:
VoxelBlockType block = terrain.GetVoxel(x, y, z);
terrain.SetVoxel(x, y, z, VoxelBlockType.StoneBrick, rebuildImmediate: true);

// Pobranie dokładnej pozycji 3D na szczycie kolumny (x, z) do spawnowania obiektów/NPC:
Vector3 spawnPos = terrain.GetCellCenterWorld(x, z, extraYOffset: 0f);
```

### Dodawanie nowego typu bloku Voxel
1. Dopisz wartość do `enum VoxelBlockType` w `Runtime/Voxel/VoxelBlockType.cs` (oraz określ jego wysokość w `VoxelBlockInfo.GetHeight` jeśli to pół-blok).
2. Przypisz mu indeks kafelka `16x16` (dla ścian `Top`, `Side`, `Bottom`) w `VoxelAtlasUtility.GetTileIndex` (`Runtime/Voxel/VoxelAtlasUtility.cs`).

---

## 4. System Postaci i 8-Kierunkowych Animacji

Paczka wykorzystuje szablony z folderu `Eris Esra's Character Template 4.2/16x32` (oraz przygotowuje pocięte arkusze `16x16`):
- Każdy arkusz posiada siatkę komórek **`48 × 48 px`** i **5 wierszy kierunkowych** (od góry do dołu):
  - `Row 0`: **Down** (przodem do kamery)
  - `Row 1`: **DownRight** (ukos dół-prawo; dla **DownLeft** włączany jest `SpriteRenderer.flipX = true`)
  - `Row 2`: **Right** (profil prawo; dla **Left** `flipX = true`)
  - `Row 3`: **UpRight** (ukos góra-prawo; dla **UpLeft** `flipX = true`)
  - `Row 4`: **Up** (tyłem do kamery)
- Wygenerowany kontroler `Animations/Character25D_Animator.controller` zawiera **7 stanów** (`Idle`, `Walk`, `Run`, `Jump`, `Punch`, `Interact`, `Hit`). Każdy stan to jednowymiarowe **`BlendTree`** sterowane parametrem `DirRow` (`0..4`).
- Skrypt `CharacterSpriteAnimator25D` przelicza wektor ruchu na `Facing8` (`SpriteDirection8`), ustawia `DirRow` oraz `flipX` i przełącza stany bez rozmytego blendowania klatek.

### Jak podmienić grafikę postaci na własnego bohatera?
Narysuj postać na szablonie `Eris Esra's Character Template 4.2/16x32` (zachowując układ 5 wierszy i komórki `48 × 48 px`), nadpisz arkusze `.png` (lub dodaj nowy folder i wskaż go w `Template25DSetupBuilder.cs`), a następnie wybierz `Tools -> 2.5D Template -> Build Complete Package & Showcase Scene`.

---

## 5. Shadery HD-2D, Oświetlenie i Interaktywna Roślinność

### `Template25D/HD2DSpriteLit` (`Shaders/HD2DSpriteLit.shader`)
Dedykowany shader 3D URP Forward+ dla `SpriteRenderer`ów w świecie 3D:
- **Rzucanie i odbieranie cieni 3D (`ShadowCaster` + `ForwardLit`):** Każdy sprite rzuca dokładny, wycięty po alfie (`_Cutoff`) cień od słońca oraz od lokalnych świateł punktowych (pochodni).
- **Wsparcie dla SSAO i Bokeh Depth of Field (`DepthOnly` + `DepthNormals`):** Alpha-clipping w passach głębi i normalnych gwarantuje czysty efekt makiety (Tilt-Shift) bez prostokątnych obwódek wokół sprite'ów.
- **Miękkie oświetlenie sprite'ów:** Parametry `_UpNormalBias`, `_WrapLighting` oraz `_Translucency` (przeświecanie światła od tyłu) sprawiają, że trawa i postacie miękko łapią ciepły blask pochodni.
- **Wiatr i uginanie trawy przez gracza:** Wierzchołki przesuwają się proporcjonalnie do kwadratu wysokości lokalnej `positionOS.y` (dzięki czemu podstawa sprite'a nigdy nie odrywa się od ziemi), reagując na globalny wektor `_HD2D_PlayerPos` aktualizowany przez `ShaderGlobalController`.

### `Template25D/HD2DVoxelLit` (`Shaders/HD2DVoxelLit.shader`)
Shader terenu voxelowego obsługujący:
- Ostry atlas pixel-art,
- Narożnikowe `Vertex Color AO` (`_VertexAOStrength`),
- Przesuwające się po ziemi cienie koron drzew (`_CanopyShadowReceive`, sterowane globalnie przez `ShaderGlobalController`),
- Pełne oświetlenie URP Forward+ (`_CLUSTER_LIGHT_LOOP`), SSAO oraz mgłę dystansową.

---

## 6. Dodawanie Interaktywnych Obiektów i Wrogów (`IHittable25D`)

Każdy obiekt na scenie posiadający `Collider` i skrypt implementujący interfejs `Template25D.Environment.IHittable25D` automatycznie reaguje na cios (`Punch`) i interakcję gracza:

```csharp
using UnityEngine;
using Template25D.Environment;

public class BreakableCrate25D : MonoBehaviour, IHittable25D
{
    public void OnHit25D(Vector3 hitOrigin, Vector3 hitDirection)
    {
        // Logika obrażeń, odrzutu, spawnowania cząsteczek lub lootu
        Debug.Log($"Skrzynia trafiona z kierunku {hitDirection}!");
    }
}
```

Gotowe przykłady w paczce:
- `InteractiveFoliage25D.cs` (`Prop_BerryBush_25D.prefab`) — sprężyste ugięcie squash-and-stretch + wyrzut cząsteczek liści przy wejściu w krzak lub uderzeniu.
- `TorchBrazier25D.cs` (`Prop_StoneTorch_25D.prefab`) — rozbłysk światła punktowego + eksplozja fizycznych iskier 3D odbijających się od schodów i voxeli (`Collision3D`).

---

## 7. Kamera i Efekt Makiety (Diorama Post-Processing)

- **`Camera25DController.cs`** (`CameraRig_25D.prefab`):
  - Używa kamery **perspektywicznej** z wąskim `FOV = 28°` i nachyleniem `Pitch = 35°` z dystansu `~18.5 m`. Daje to autentyczną paralaksę 3D przy zachowaniu czytelności pixel-artu.
  - Automatycznie synchronizuje `DepthOfField.focusDistance` z aktualną odległością kamery od gracza — nawet gdy gracz wspina się po schodach lub skacze na wysokie klify, zawsze pozostaje idealnie ostry, a pierwszy i daleki plan są miękko rozmyte.
- **`HD2D_DioramaVolumeProfile.asset`** (`Settings/`):
  - **Bokeh Depth of Field** (efekt Tilt-Shift),
  - **Bloom** (ciepła poświata pochodni i iskier),
  - **Vignette** (filmowe przyciemnienie brzegów),
  - **ACES Tonemapping + Shadows/Midtones/Highlights** (chłodne indygowe cienie skontrastowane ze złotymi światłami punktowymi).
