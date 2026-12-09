# FM Održavanje

Desktop program (Windows) za praćenje održavanja objekata (facility management) sa BIM modelom iz Revita.

## Funkcije
- **Projekat** – jedan `.fmdb` fajl (SQLite baza) sa nalozima i planovima; IFC model se kopira u folder `Modeli` pored njega.
- **Pregled** – otvoreni, hitni i zakasneli nalozi, preventiva koja kasni ili dolazi u narednih 7 dana, trošak tekućeg meseca.
- **Nalozi / prijave kvarova** – tip, prioritet, status, lokacija, oprema, rok, izvršilac, trošak; pretraga i filter; izvoz u Excel (CSV).
- **Preventivno održavanje** – planovi sa intervalom u danima, sledeći rok, „Izvršeno danas", nalog iz plana.
- **3D model (IFC)** – stablo elemenata po spratu i kategoriji, svojstva elementa (Revit parametri), prijava kvara sa elementa, elementi sa otvorenim nalozima obojeni po prioritetu, „Prikaži u modelu" iz naloga.

Nalog je vezan za element preko IFC GlobalId, pa veza ostaje i kad ponovo eksportuješ model iz Revita.

## Preuzimanje
GitHub → **Actions** → poslednji uspešan „Build" → *Artifacts* → `FmOdrzavanje-win-x64` (zip).
Raspakuj i pokreni `FmOdrzavanje.exe` (.NET je uključen, ništa ne treba instalirati).
Za verzije sa tagom (`v0.1.0`…) zip je i na stranici **Releases**.

## Eksport iz Revita
File → Export → IFC. Preporuka: IFC 2x3 Coordination View 2.0 ili IFC4 Reference View, uključi
„Export Revit property sets" i „Export base quantities".

## Struktura
| Projekat | Opis |
|---|---|
| `src/Fm.Core` | Modeli, SQLite baza, logika pregleda (bez UI-ja) |
| `src/Fm.Ifc` | Čitanje IFC-a (xBIM): stablo, svojstva, 3D geometrija |
| `src/Fm.App` | WPF program (Helix Toolkit za 3D) |
| `tests/*` | xUnit testovi |

## Razvoj
- .NET 8 SDK, Windows (Visual Studio 2022 ili `dotnet build`).
- Testovi za IFC koriste javni uzorak `AC20-FZK-Haus.ifc` u `tests/data/` (nije u repou; CI ga preuzima).

## Biblioteke
[xBIM](https://github.com/xBimTeam) (CDDL), [Helix Toolkit](https://github.com/helix-toolkit/helix-toolkit) (MIT),
[CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) (MIT), Microsoft.Data.Sqlite (MIT), Dapper (Apache-2.0).
