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

open <http://localhost:5196> and drop in a scanned letter (image or PDF).

## config

everything lives in `DeskConcierge.Api/appsettings.json`:

- `Language`: `de` or `en`, switches the ui and the language the llm writes summaries in
- `Llm`: endpoint and model (swap which line is commented out), `Think` (off by default, a lot faster)
  and `TimeoutMinutes`
- `Ocr`: tesseract languages (`deu+eng`) and the dpi pdfs get rasterized at
- `Storage` + `ConnectionStrings`: where inbox, archive and the sqlite db live, all under `data/` by default

## maintenance

- `POST /api/documents/rebuild`: rebuilds the db from the json sidecars in `data/store/`. happens on its own at startup
  when the db is empty
- `POST /api/documents/reprocess`: runs every finished or failed doc through ocr + llm again, e.g. after switching
  the model. single docs can be re-run from the ui

## tests

```
dotnet test
```

xUnit. no running model needed, the LLM and OCR are faked.

## todo

- image preprocessing: straighten/crop a crooked phone photo into a clean scan
- ui improvements + maybe a logo
