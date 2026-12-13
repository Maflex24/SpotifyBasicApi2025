# Release 4.0.0

Porównanie zmian między `3.11.0` i `4.0.0`.

## Konta Spotify dla administratora

- Nowa zakładka **Konta Spotify** pokazuje potwierdzone profile Spotify oraz starsze konta, dla których istnieją dane biblioteki lub inne ślady korzystania z aplikacji.
- Przy każdym koncie dostępne są Spotify ID, ostatnie logowanie Spotify, ostatnie użycie aplikacji i liczba aktywnych dni w 30-dniowym oknie UTC.
- Widok podaje liczbę obserwowanych artystów, zapisanych albumów i utworów oraz własnych playlist. Pokazuje również datę ostatniej udanej synchronizacji każdej kategorii.
- Liczniki tagów obejmują utworzone tagi i ich użycia. Rozwinięcie konta pokazuje nazwy tagów i liczbę przypisań.
- Dostęp do raportu i szczegółów tagów wymaga systemowej sesji administratora. Aktywność jest zapisywana najwyżej raz dziennie dla konta, z aktualizacją czasu ostatniego użycia.

## Uproszczone widoki biblioteki

- Widoki albumów, artystów, utworów i utworów playlist korzystają ze spójniejszego wyglądu etykiet tagów. Lista `+N` rozwija pozostałe przypisania.
- Kafelki albumów pokazują liczbę utworów na okładce. Ikony notatki i tagowania oraz menu innych działań znajdują się na okładce, a wskaźnik popularności został usunięty.
- Okładki albumów mają łagodniejsze przyciemnienie. Pasek filtrów na dużych ekranach jest wyśrodkowany i ograniczony do maksymalnej szerokości.
- Grupy wykonawców w widoku albumów przenoszą działania do menu **Akcje**. Można też ukryć ich gatunki w filtrze.
- Pasek sesji i przyklejone filtry mają odświeżony wygląd. Panele filtrów działają w układzie dostosowanym do dostępnej szerokości.

## Nawigacja i platforma

- Pasek boczny można zwinąć. Wybrany stan jest zapamiętywany, a nawigacja pokazuje ikony oraz wersję wydania.
- Frontend i API korzystają z platformy .NET 10.
- Resetowanie filtrów w widoku biblioteki obejmuje osobną akcję dla bieżącej karty.

## Weryfikacja

- Frontend zbudowano bez ostrzeżeń i błędów.
- Zmiany układu sprawdzono w przeglądarce przy szerokościach od 320 px do 2560 px, w tym przewijanie, menu akcji i responsywność kafelków.
- Testy panelu kont Spotify zakończyły się wynikiem 65 zaliczonych testów. Test integracyjny MySQL został pominięty z powodu braku lokalnego połączenia testowego.
