# DeskConcierge

A small tool for household mail. Upload a letter and DeskConcierge runs OCR, pulls the obvious
fields with regex, lets a local LLM read the rest (who sent it, what it is all about, any
deadlines), and files the original into a folder structure you can actually navigate.
Files stay the source of truth, the database is just a throwaway index.


## how it works

`ingest -> OCR -> heuristics -> LLM -> archive -> happy user`

- **ingest**: upload, hash, dedup, drop in `data/inbox/`, queue it. the upload returns right away, a background worker does the rest one doc at a time
- **OCR**: Tesseract (CLI), German + English, confidence per word
- **heuristics**: regex for IBAN (mod-97 checked), date, amount, invoice number, each with a confidence
- **LLM**: local Ollama reads the OCR text and returns sender / type / summary / dates / action-needed as forced JSON
- **archive**: original moves to `data/store/{year}/{sender}/{date}_{slug}_{ref}.ext`, with a JSON sidecar next to it


## running it

you need:

- .NET 9 SDK
- Tesseract + poppler (for PDFs): `brew install tesseract tesseract-lang poppler`
- Ollama: `brew install --cask ollama` (the plain brew formula didn't work for me), then `ollama pull gemma4:12b`

then:

```
dotnet run --project DeskConcierge.Api
```

open <http://localhost:5196> and drop in a scanned letter (image or PDF). the model is set in
`DeskConcierge.Api/appsettings.json` under `Llm`. switch it by swapping which line is commented out.

inbox, archive and the sqlite db live under `data/`, the paths are set in
`DeskConcierge.Api/appsettings.json` under `Storage`.

the language (`de` or `en`) is set under `Language` in the same file. it switches the ui and the
language the llm writes summaries in.

## tests

```
dotnet test
```

xUnit. no running model needed, the LLM and OCR are faked.

## todo

- reprocessing for already-archived docs (currently only re-runs the pipeline on inbox leftovers, not files already filed into `data/store/`)
- image preprocessing: straighten/crop a crooked phone photo into a clean scan
- rebuild the db from the json sidecars
