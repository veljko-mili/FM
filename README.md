# FM Održavanje

Mobilna web aplikacija za praćenje održavanja objekata (facility management).

## Funkcije
- **Radni nalozi / prijave kvarova** – naslov, tip, prioritet, lokacija, oprema, status, rok, izvršilac, trošak, napomena.
- **Preventivno održavanje** – planovi sa intervalom (u danima); aplikacija računa sledeći datum, označava šta kasni, „Izvršeno danas" i „Napravi nalog" iz plana.
- **Pregled** – otvoreni, hitni i zakasneli nalozi, preventiva koja kasni ili dolazi u narednih 7 dana, trošak tekućeg meseca.
- **3D model (IFC)** – učitaj IFC eksportovan iz Revita: 3D prikaz, stablo elemenata po spratu i kategoriji, svojstva elementa (parametri iz Revita), prijava kvara/naloga direktno sa elementa. Elementi sa otvorenim nalozima su obojeni po prioritetu (crveno = hitno). Iz naloga: „Prikaži u modelu".
- **Backup** – izvoz/uvoz podataka u JSON.

Podaci se čuvaju lokalno u browseru na uređaju koji koristiš (nalozi u localStorage, IFC model u IndexedDB). Nalog je vezan za element preko IFC GlobalId, pa veza ostaje i kad ponovo eksportuješ model iz Revita.

## Eksport iz Revita
File → Export → IFC. Preporuka: IFC 2x3 Coordination View 2.0 ili IFC4 Reference View, uključi „Export Revit property sets" i „Export base quantities".

## Biblioteke
`vendor/` sadrži [three.js](https://threejs.org) (MIT) i [web-ifc](https://github.com/ThatOpen/engine_web-ifc) (MPL-2.0).

## Pokretanje
Otvori `index.html` u browseru, ili koristi GitHub Pages verziju. Na telefonu: „Dodaj na početni ekran" za prikaz kao aplikacija.
