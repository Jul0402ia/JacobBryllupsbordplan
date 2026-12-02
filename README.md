# Bryllupsbordplan

Indret bryllupslokalet set oppefra, og giv hver gæst en stol. Appen er bygget i C# med ASP.NET Core Blazor Web App (Interactive Server), Entity Framework Core og SQLite. Brugerfladen er på dansk.

## Start på din egen computer

1. Installer **.NET 10 SDK** fra [.NETs downloadside](https://dotnet.microsoft.com/download/dotnet/10.0). Vælg SDK til dit styresystem.
2. På [GitHub](https://github.com/Jul0402ia/JacobBryllupsbordplan) kan du vælge **Code → Download ZIP** og pakke mappen ud. Hvis du bruger Git, kan du i stedet køre `git clone https://github.com/Jul0402ia/JacobBryllupsbordplan.git`.
3. Åbn en terminal i den udpakkede mappe med filen `JacobBryllupsbordplan.csproj`. Skriv følgende, og tryk Enter.

   ```sh
   dotnet run
   ```

4. Åbn [http://localhost:3000](http://localhost:3000) i en moderne browser. Lad terminalen være åben, mens du arbejder. Første opstart henter projektets pakker fra internettet.
5. Når du er færdig, kan du stoppe appen med **Ctrl+C** i terminalen. Brug samme mappe og samme kommando næste gang.

Hvis port 3000 er optaget, kan du køre `dotnet run -- --urls http://localhost:3001` og åbne [http://localhost:3001](http://localhost:3001).

## Prøv funktionerne

Begynd med fiktive gæster. Hver gyldig ændring gemmes automatisk i `App_Data/bordplan.db`. Brug eventuelt en kopi af appmappen til afprøvning, hvis du allerede har en rigtig bordplan.

| Afprøv | Det skal du se |
| --- | --- |
| Åbn appen. Opret et rundt bord med 8 stole, et firkantet med 6 og et rektangulært med 10. Prøv at genbruge et bordnavn eller skrive 21 stole. | Lokalet kan vises tomt. De tre borde har hver sin form og det rigtige antal nummererede stole. Ugyldige indtastninger giver en fejl. |
| Tilføj **Anna Jensen** og **Émilie O’Connor** i gæstelisten. Prøv derefter `  anna   jensen  `. | De to gæster vises under **Ikke placeret**, og dubletten afvises. |
| Træk Anna fra listen til stol 8. Træk Émilie til samme stol og derpå til gulvet. Prøv også at slippe hende midt på bordet og på en ledig stol. | Anna bliver på stol 8. Émilie beholder sin status ved ugyldige træk og vises på stolen efter et gyldigt træk. |
| Flyt en gæst fra stol til stol ved samme bord og mellem to borde. Slip en placeret gæst i området **Ikke placeret**. | Gæsten vises kun én gang. Den gamle stol bliver ledig, og status og statistik opdateres. Du kan også vælge en gæst fra listen og klikke på en stol. |
| Træk et bord med en gæst til kanten af lokalet. Brug bordets fane **Borde** til at kontrollere antallet af ledige og optagede stole. | Bord, stole og gæster flyttes samlet og bliver i lokalet. De øvrige borde står stille. |
| Klik på bordet for at omdøbe det. Forsøg at fjerne stol 8, mens den er optaget. Flyt derefter gæsten og prøv igen. | Navnet ændres i både lokale og gæsteliste. Optagede stole skal frigives, før de kan fjernes. |
| Rediger en placeret gæsts navn med blyanten. Peg på gæstens stol. Søg efter en del af navnet, og ryd søgningen igen. | Det nye navn vises ved stolen og i listen, og gæsten sidder stadig samme sted. |
| Slet et bord med en gæst. Prøv både **Annuller** og **Slet bord**. Slet derefter en anden placeret gæst fra gæstelisten. | Annullering bevarer data. Gæsten ved det slettede bord placeres tilbage på listen. Gæstens egen sletteknap fjerner gæsten og frigiver stolen. |
| Zoom ind, flyt et bord eller en gæst, og klik på procenttallet. Skift bordform, og prøv **Rotér 90°**. | Zoom skalerer hele planen uden at ændre koordinaterne. Stolenumre og gæsteplaceringer bevares, når et bord ændrer form eller roteres. |
| Vælg **Byt pladser** med to placerede gæster. Træk derefter en gæst til skraldespanden og prøv at annullere. | Gæsterne bytter præcis de to valgte stole. Skraldespanden viser en bekræftelse. |
| Placér alle gæster. Stop appen med **Ctrl+C**, start den igen, og åbn siden. | Status bliver automatisk **Bordplanen er færdig**. Den samme plan med bordpositioner og individuelle siddepladser vises efter genstart. |
| På en prøveplan kan du vælge **Nulstil**. Prøv først at annullere, og gentag derefter med bekræftelse. | Bordplanen tømmes først ved bekræftelse. Statistikken nulstilles. |

## Rammer for versionen

Appen gemmer én bordplan pr. appmappe og er beregnet til én bruger på en computer med mus og tastatur. Der kan oprettes 20 borde med 1–20 stole hver. Borde kan overlappe. Når du reducerer antallet af stole, fjernes stolene med de højeste numre først. Ved ændring af bordform eller rotation flytter appen kun bordet, hvis det er nødvendigt for at holde det helt inden for lokalet.

Brugerens afprøvning er sidste trin i kravspecifikationens Definition of Done.
