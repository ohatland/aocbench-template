# AocBench: mal for løsninger

Alt du trenger for å skrive og måle en C#-løsning til [AocBench](https://aocbench.hatland.dev)
på egen maskin, med samme `ISolver`, samme byggeinnstillinger og samme målemetode som portalen.

## Kom i gang

Du trenger .NET 10 SDK.

1. Klon repoet.
2. Kopier `template/` til en ny mappe inne i repoet, for eksempel `solutions/01-1/`.
   Mappen må ligge inne i repoet, ellers finner ikke prosjektet byggeinnstillingene.
3. Skriv løsningen i `Solver.cs`.
4. Kjør den mot inputen din, fra mappen du laget:

   ```bash
   dotnet run -c Release -- solve input.txt
   ```

5. Mål den, og sjekk svaret samtidig:

   ```bash
   dotnet run -c Release -- bench input.txt --expected svar.txt
   ```

Når du er fornøyd, limer du inn innholdet i `Solver.cs` i editoren på portalen.
Mappen `solutions/` er med i `.gitignore`, så inputene dine blir ikke sjekket inn ved et uhell.

## Reglene for en løsning

- Nøyaktig én klasse implementerer `AocBench.ISolver`, med en offentlig konstruktør uten parametre.
- `Solve(string input)` får hele inputen som tekst og returnerer svaret som tekst.
- Inputen har alltid `\n` som linjeskift og aldri linjeskift eller blanke linjer til slutt, så `input.Split('\n')`
  gir ingen tom linje på slutten. Det gjelder både her og på portalen.
- Del 1 og del 2 er to separate løsninger.
- Løsningen må gi samme svar hver gang den kalles. Den kalles tusenvis av ganger i samme
  prosess, så ikke husk noe i statiske felt.
- Ingen egen `Program.cs` og ingen NuGet-pakker. Byggeinnstillingene er faste (`build/Solution.props`).
- Det du skriver med `Console.WriteLine` forkastes under måling.

## Hva som ligger her

| Mappe | Innhold |
|---|---|
| `template/` | Utgangspunkt for en ny løsning |
| `build/` | De faste byggeinnstillingene og inngangspunktet alle løsninger får |
| `src/AocBench/` | `ISolver` og målingen bak `solve` og `bench` |

Tidene du får lokalt kan ikke sammenlignes med portalens: der kjører alt på en Raspberry Pi 4.
Bruk dem til å sammenligne dine egne versjoner.

Filene her er en kopi fra portalens repo og oppdateres derfra.
