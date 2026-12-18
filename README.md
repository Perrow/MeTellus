# MeTellus

Ett lokalt API-testverktyg för utvecklingsmiljöer (.NET 10, Avalonia). Windows är första målplattformen; den gemensamma logiken är plattformsoberoende.

## Kom igång

Installera .NET 10 SDK. Öppna MeTellus.sln i Visual Studio eller kör:

```powershell
dotnet restore MeTellus.sln
dotnet build MeTellus.sln
dotnet test MeTellus.sln
dotnet run --project src/MeTellus.App
```

Exempelarbetsytan kopieras till programmets utdatakatalog. Kopiera gärna hela examples till en egen katalog och välj den under Inställningar. Exempel-URL:en är lokal och kräver en egen testserver. Välj miljö, aktörstyp, aktör och anrop, generera body, kontrollera XML och skicka.

För ett nytt anrop: välj aktörstyp, klicka Nytt anrop, fyll i namnet, verbet, den fullständiga miljö-URL:en och eventuell body/mall, spara. Aktörstyper och aktörer redigeras via **Hantera aktörer…** i API-arbetsytan eller **Hantera aktörstyper och aktörer…** under Inställningar. Skapa, byt namn eller ta bort typer och aktörer. ID är stabilt efter skapande; en typ som har aktörer eller anrop kan inte tas bort. I aktörsformuläret finns flikar för identitet och certifikat, headers, testdata och CSV-bindningar. Fält av typen Text sparas som strängar; välj JSON för tal, boolean, objekt eller listor. Certifikatlösenord hanteras fortfarande lokalt i API-arbetsytan. Ändringar sparas till metellus.json och läses in när hanteringsfönstret stängs. Spara pågående ändringar av anrop innan hanteringen öppnas.

Miljöer och definitioner av gemensamma CSV-källor redigeras i metellus.json (för hand eller i inställningsfliken). Läs in arbetsytan efter externa ändringar.

## Certifikat och miljöer

Anropskatalogen innehåller metellus.json, mallar, CSV och XSD. Certifikatkatalogen anges separat. Aktörens `certificate` är en relativ PFX/P12-sökväg och `headers` är en uppsättning HTTP-headers. Aktörens headers prioriteras över anropsheaders vid inläsning. Redigera vid behov inför sändning. Ny HTTP-klient per request isolerar klientcertifikaten; servercertifikat valideras normalt och redirects följs inte. För interna CA:er måste CA:n vara betrodd i utvecklarens operativsystem.

Lösenord anges lokalt. På Windows kan de sparas krypterat med DPAPI CurrentUser utanför arbetsytan (%LOCALAPPDATA%/MeTellus/settings.json); på andra plattformar anges lösenord på nytt. Lägg aldrig produktionscertifikat, hemliga headers eller verkliga personuppgifter i en delad testkonfiguration. Exempelcertifikat ingår inte. Separat Git-hanterad certifikatkatalog kan administreras av er; programmets egen .gitignore exkluderar privata nyckelfiler.

## Testdata och mallar

Källor deklareras i JSON under sources och kan återanvändas av flera anrop. CSV-rubriker är fältnamn (läses som text, inklusive inledande nollor). Exempel:

```json
"sources": {
  "persons": {"file":"data/persons.csv","delimiter":";"}
}
```

En aktör kan definiera en namngiven källa i sources med source, filterColumn och valfritt filterValue (förvalt: aktörens ID), eller data med egna värden/listor. Exempel: `actor.employees`.

Scriban (BSD-2-Clause) används för mallarna. Varje mall styr XML-formatet. Använd filtret `| xml` vid insättning i XML för att escape:a data. Exempel:

```xml
{{ p = pick (rows "persons") }}
<Person><Name>{{ p.first_name | xml }} {{ p.last_name | xml }}</Name></Person>
```

```xml
{{ p = pick (rows "persons") }}
<Employee id="{{ p.id | xml }}">{{ p.first_name | xml }}</Employee>
```

- rows "name", where_rows "name" "column" "value", pick: lista, filtrering, val.
- person, organization: objekt med namn, adress och test-e-post.
- first_name, last_name, company, street, postcode, city, email: svenska Bogus-värden.
- number min max, text length, guid: slumpvärden; valfritt seed i UI.
- relative_date years months days hours "format": utgår från en referenstid per rendering.
- test_id "source" "column": slumpmässigt testnummer ur godkänd CSV.
- test_personnummer "source" "column" "12-": formattering och kontrollsiffervalidering. Använd reserverade testpersonnummer från Skatteverket; 12-siffrigt format kräver århundrade i källan.
- synthetic_orgnr: endast syntaktisk organisationsnummergenerering i isolerat test, ingen garanti om att numret är oregistrerat.
- for / end, if / end: vanliga Scriban-konstruktioner. Använd inte riktiga personuppgifter eller produktionsdata.
- Renderad body skickas som den visas; klicka Generera body för ny generering.
- XML med syntaxfärger, formatering och validering. XSD kan ha lokala includes/imports; välj rotnamn och skapa XML-skelett. Det är en startpunkt, inte en komplett schemagenerator: mer komplexa constraints, rekursion, valfria element och vissa typer kan behöva kompletteras manuellt. Validera därefter.

## Verifiering

GitHub Actions bygger och testar på Windows och Ubuntu. Enhetstester täcker konfiguration, CSV, mallar, validering, dataåteranvändning och generering; integrationstest kör HTTP och mTLS med temporära certifikat och två klientidentiteter. Testet använder en isolerad temporär CA genom intern, testspecifik trust och ändrar inte operativsystemets certifikatarkiv. Det verifierar även att den vanliga klienten avvisar servern när CA:n inte är betrodd.

## Teknik och begränsningar

Avalonia UI (MIT), AvaloniaEdit, Scriban (BSD-2-Clause), CsvHelper (Apache-2.0/MS-PL), Bogus (MIT). .NET 10. Konfiguration i JSON, CSV för testdata. Gränssnittet stöder systemtema, ljust och mörkt. Inget Mac-paket eller installerare har tagits fram ännu. Gränssnittstekniken är vald för att framtida Mac-stöd ska vara möjligt.
