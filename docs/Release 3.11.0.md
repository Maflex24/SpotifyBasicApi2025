# Release 3.11.0

Porównanie zmian między `3.10.0` i `3.11.0`.

## Sortowanie według wag wybranych tagów

- Listy albumów, artystów i utworów pozwalają wybrać tagi uwzględniane przy sortowaniu według wagi spośród tagów włączonych w filtrach.
- Tryb **Równorzędne** porównuje najwyższą wagę wybranych tagów przy sortowaniu malejącym oraz najniższą przy sortowaniu rosnącym.
- Tryb **Priorytety** pozwala ustawić kolejność tagów i osobny kierunek sortowania dla każdego z nich. Kolejny tag rozstrzyga remisy poprzedniego.
- Pozycje bez wagi danego tagu trafiają za pozycje z przypisaną wagą. Remisy rozstrzygają nazwa i identyfikator pozycji, co stabilizuje kolejność przy paginacji.
- Przy uwzględnianiu tagów wykonawców na liście albumów porównanie korzysta z najsilniejszego przypisania każdego tagu do albumu lub jego wykonawców.
- Wybór tagów, priorytetów i kierunków jest zapamiętywany lokalnie oraz w zapisanych filtrach. Po usunięciu tagu z filtrów wybór sortowania jest aktualizowany.

## Responsywny widok albumów

- Od szerokości okna 641 px siatka stosuje wariant **Duże** z minimalną szerokością kolumny 260 px i maksymalną szerokością kafelka 360 px przy standardowym rozmiarze czcionki.
- Liczba kolumn zależy od miejsca dostępnego obok menu. Kafelki mogą się rozciągać przed dodaniem następnej kolumny, a ograniczenie maksymalnej szerokości zapobiega nadmiernemu powiększaniu pojedynczych okładek.
- Układ obejmuje zwykłą listę i albumy pogrupowane według wykonawcy. Długie nazwy albumów, wykonawców i tagów zawijają się w obrębie kafelka.
- Pasek filtrów i zapisane filtry reagują na szerokość obszaru treści. Przy mniejszej ilości miejsca przyciski odtwarzania przechodzą do osobnego wiersza i zawijają się, także po pojawieniu się akcji powrotu do wyników po losowaniu.

## Zmiany techniczne i weryfikacja

- API list albumów, artystów i utworów obsługuje parametry `tagWeightMode` (`equal` lub `priority`) oraz `tagWeightTags`. Sortowanie jest wykonywane przed paginacją.
- Wdrożenie wymaga aktualizacji frontendu i backendu.
- Frontend zbudowano komendą `dotnet build Frontend/Frontend.csproj --no-restore`.
- `dotnet test Tests/TagDateSorting.Tests/TagDateSorting.Tests.csproj --no-restore -p:OutputPath=bin/ReleaseQa/net8.0/ --verbosity minimal` zakończyło się wynikiem 53 zaliczonych testów. Test integracyjny MySQL został pominięty z powodu braku skonfigurowanego połączenia.
