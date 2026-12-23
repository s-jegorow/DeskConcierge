const TEXTS = {
  de: {
    search: "Suchen ...",
    clearSearch: "Suche leeren",
    filter: "Filter",
    allTypes: "Alle Typen",
    allYears: "Alle Jahre",
    onlyAction: "Nur Handlungsbedarf",
    groupBy: "Gruppieren",
    groupTime: "Zeit",
    groupSender: "Absender",
    groupType: "Typ",
    upload: "Hochladen",
    loading: "Wird geladen ...",
    dropHere: "Dateien hier ablegen",
    unknownSender: "Unbekannter Absender",
    otherType: "Sonstiges",
    nothingUploaded: "Noch nichts hochgeladen.",
    noMatches: "Keine Treffer.",
    noSelection: "Kein Dokument ausgewählt.",
    loadFailed: "Dokumente konnten nicht geladen werden.",
    resultCount: "{count} von {total} Dokumenten",
    processing: "Wird verarbeitet ...",
    queued: "In der Warteschlange",
    uploading: "Wird hochgeladen ...",
    waiting: "Wartet",
    dismiss: "Ausblenden",
    uploadFailed: "Fehler beim Upload",
    unsupportedType: "Dateityp nicht unterstützt",
    added: "{count} hinzugefügt",
    duplicate: "{count} Duplikat",
    duplicates: "{count} Duplikate",
    failed: "{count} fehlgeschlagen",
    actionRequired: "Handlungsbedarf",
    received: "Eingang",
    summary: "Zusammenfassung",
    noSummary: "Keine Zusammenfassung.",
    fields: "Felder",
    docDate: "Dokumentdatum",
    amount: "Betrag",
    iban: "IBAN",
    invoiceNumber: "Rechnungsnr.",
    appointments: "Fristen & Termine",
    original: "Original",
    fullText: "Volltext",
    openOriginal: "Original ansehen",
    ocrAccuracy: "OCR-Genauigkeit",
    noText: "Kein Text erkannt.",
    copy: "Kopieren",
    delete: "Löschen",
    reprocess: "Neu analysieren",
    reprocessFailed: "Neu analysieren fehlgeschlagen",
    removeAction: "Handlungsbedarf entfernen",
    saveFailed: "Speichern fehlgeschlagen",
    confirmDelete: "Wirklich löschen?",
    deleted: "Gelöscht.",
    deleteFailed: "Löschen fehlgeschlagen",
    errorOcrUnavailable: "Texterkennung nicht installiert",
    errorOcrFailed: "Datei konnte nicht gelesen werden",
    errorProcessingFailed: "Verarbeitung fehlgeschlagen",
    months: ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"]
  },
  en: {
    search: "Search ...",
    clearSearch: "Clear search",
    filter: "Filter",
    allTypes: "All types",
    allYears: "All years",
    onlyAction: "Action required only",
    groupBy: "Group by",
    groupTime: "Date",
    groupSender: "Sender",
    groupType: "Type",
    upload: "Upload",
    loading: "Loading ...",
    dropHere: "Drop files here",
    unknownSender: "Unknown sender",
    otherType: "Other",
    nothingUploaded: "Nothing uploaded yet.",
    noMatches: "No matches.",
    noSelection: "No document selected.",
    loadFailed: "Could not load documents.",
    resultCount: "{count} of {total} documents",
    processing: "Processing ...",
    queued: "Queued",
    uploading: "Uploading ...",
    waiting: "Waiting",
    dismiss: "Dismiss",
    uploadFailed: "Upload failed",
    unsupportedType: "File type not supported",
    added: "{count} added",
    duplicate: "{count} duplicate",
    duplicates: "{count} duplicates",
    failed: "{count} failed",
    actionRequired: "Action required",
    received: "Received",
    summary: "Summary",
    noSummary: "No summary.",
    fields: "Fields",
    docDate: "Document date",
    amount: "Amount",
    iban: "IBAN",
    invoiceNumber: "Invoice no.",
    appointments: "Deadlines & dates",
    original: "Original",
    fullText: "Full text",
    openOriginal: "Open original",
    ocrAccuracy: "OCR accuracy",
    noText: "No text recognized.",
    copy: "Copy",
    delete: "Delete",
    reprocess: "Analyze again",
    reprocessFailed: "Could not start analysis",
    removeAction: "Remove action required",
    saveFailed: "Saving failed",
    confirmDelete: "Really delete?",
    deleted: "Deleted.",
    deleteFailed: "Delete failed",
    errorOcrUnavailable: "Text recognition not installed",
    errorOcrFailed: "File could not be read",
    errorProcessingFailed: "Processing failed",
    months: ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"]
  }
};

let lang = "de";

function t(key, values) {
  let text = TEXTS[lang][key] ?? key;
  if (values) {
    for (const [name, value] of Object.entries(values))
      text = text.replace("{" + name + "}", value);
  }
  return text;
}

function applyTexts() {
  document.documentElement.lang = lang;
  document.querySelectorAll("[data-i18n]").forEach(el => el.textContent = t(el.dataset.i18n));
  document.querySelectorAll("[data-i18n-placeholder]").forEach(el => el.placeholder = t(el.dataset.i18nPlaceholder));
  document.querySelectorAll("[data-i18n-title]").forEach(el => el.title = t(el.dataset.i18nTitle));
}

async function loadConfig() {
  try {
    const response = await fetch("/api/config");
    const config = await response.json();
    if (TEXTS[config.language]) lang = config.language;
  } catch {
    lang = "de";
  }
}

let docs = [];
let selectedId = null;
let detailView = "original";
let groupBy = "time";
let uploads = [];
let uploadRunning = false;
let renderedDetailKey = null;
let pollTimer = null;
let nextUploadId = 1;

function esc(str) {
  if (str == null) return "";
  return String(str)
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;");
}

// upload timestamp (ISO) -> DD.MM.YYYY for display
function fmtDate(iso) {
  const d = new Date(iso);
  if (isNaN(d)) return "";
  const p = n => String(n).padStart(2, "0");
  return `${p(d.getDate())}.${p(d.getMonth() + 1)}.${d.getFullYear()}`;
}

function getYear(doc) { return String(new Date(doc.created).getFullYear()); }
function getYearMonth(doc) {
  const d = new Date(doc.created);
  return d.getFullYear() + "-" + String(d.getMonth() + 1).padStart(2, "0");
}
function formatYearMonth(ym) {
  const [y, m] = ym.split("-");
  return t("months")[+m - 1] + " " + y;
}

// map the api document onto the shape the view uses; date axis is the upload time (reliable), not the heuristic doc date
function mapDoc(d) {
  return {
    id: d.id,
    sender: d.sender || t("unknownSender"),
    type: d.documentType || t("otherType"),
    created: d.createdAt,
    dateDisplay: fmtDate(d.createdAt),
    docDate: d.date || null,
    ocrConfidence: d.ocrConfidence,
    summary: d.summary || "",
    actionRequired: d.actionRequired === true,
    amount: d.amount || null,
    iban: d.iban || null,
    invoiceNumber: d.invoiceNumber || null,
    originalPath: d.originalPath || "",
    appointments: Array.isArray(d.appointments) ? d.appointments : [],
    ocrText: d.ocrText || "",
    status: d.status || "done",
    errorCode: d.errorCode || null,
    processingStartedAt: d.processingStartedAt || null,
    fileName: (d.originalPath || "").split(/[\\/]/).pop().replace(/^[0-9a-f]{32}_/, "")
  };
}

function isBusy(doc) {
  return doc.status === "pending" || doc.status === "processing";
}

function errorTextFor(code) {
  return t(ERROR_KEYS[code] ?? "errorProcessingFailed");
}

function elapsedHtml(since) {
  return `<span class="elapsed" data-since="${since}">${formatElapsed(since)}</span>`;
}

function statusMeta(doc) {
  if (doc.status === "pending") return esc(t("queued"));
  // count from the start of this run, not the upload, otherwise reprocessing time is messed up
  if (doc.status === "processing") return `${esc(t("processing"))} ${elapsedHtml(Date.parse(doc.processingStartedAt ?? doc.created))}`;
  if (doc.status === "failed") return `<span class="pending-error">${esc(errorTextFor(doc.errorCode))}</span>`;
  return `${esc(doc.type)} &middot; ${esc(doc.dateDisplay)}`;
}

function populateFilters() {
  const types = [...new Set(docs.map(d => d.type))].sort((a, b) => a.localeCompare(b, lang));
  const years = [...new Set(docs.map(d => getYear(d)))].sort((a, b) => +b - +a);

  const selType = document.getElementById("filter-type");
  const prevType = selType.value;
  selType.innerHTML = `<option value="">${esc(t("allTypes"))}</option>`;
  types.forEach(t => selType.add(new Option(t, t)));
  if ([...selType.options].some(o => o.value === prevType)) selType.value = prevType;

  const selYear = document.getElementById("filter-year");
  const prevYear = selYear.value;
  selYear.innerHTML = `<option value="">${esc(t("allYears"))}</option>`;
  years.forEach(y => selYear.add(new Option(y, y)));
  if ([...selYear.options].some(o => o.value === prevYear)) selYear.value = prevYear;
}

function getFilteredDocs() {
  const q = document.getElementById("search-input").value.trim().toLowerCase();
  const typeVal = document.getElementById("filter-type").value;
  const yearVal = document.getElementById("filter-year").value;
  const onlyAction = document.getElementById("filter-action").checked;

  return docs.filter(doc => {
    if (typeVal && doc.type !== typeVal) return false;
    if (yearVal && getYear(doc) !== yearVal) return false;
    if (onlyAction && !doc.actionRequired) return false;
    if (q) {
      const haystack = [
        doc.sender, doc.type, doc.summary, doc.amount,
        doc.iban, doc.invoiceNumber, doc.docDate, doc.dateDisplay, doc.ocrText
      ].map(v => (v || "").toLowerCase()).join(" ");
      if (!haystack.includes(q)) return false;
    }
    return true;
  });
}

function groupDocs(filtered, groupBy) {
  const sorted = [...filtered].sort((a, b) => new Date(b.created) - new Date(a.created));

  if (groupBy === "time") {
    const map = new Map();
    sorted.forEach(doc => {
      const key = getYearMonth(doc);
      if (!map.has(key)) map.set(key, []);
      map.get(key).push(doc);
    });
    return [...map.entries()].map(([key, items]) => ({ label: formatYearMonth(key), items }));
  }

  const keyOf = groupBy === "sender" ? (d => d.sender) : (d => d.type);
  const map = new Map();
  sorted.forEach(doc => {
    const key = keyOf(doc);
    if (!map.has(key)) map.set(key, []);
    map.get(key).push(doc);
  });
  return [...map.entries()]
    .sort((a, b) => a[0].localeCompare(b[0], lang))
    .map(([key, items]) => ({ label: key, items }));
}

function formatElapsed(startedAt) {
  const seconds = Math.floor((Date.now() - startedAt) / 1000);
  return Math.floor(seconds / 60) + ":" + String(seconds % 60).padStart(2, "0");
}

function updateElapsed() {
  document.querySelectorAll(".elapsed").forEach(el => {
    el.textContent = formatElapsed(Number(el.dataset.since));
  });
}

// placeholder while the file is uploading, processing status comes from the server afterwards
function renderPendingItem(upload) {
  const item = document.createElement("div");
  item.className = "doc-item pending";

  let meta;
  if (upload.state === "error") {
    meta = `<span class="pending-error">${esc(upload.error)}</span><button class="pending-close" title="${esc(t("dismiss"))}">&#x2715;</button>`;
  } else if (upload.state === "running") {
    meta = `${esc(t("uploading"))} ${elapsedHtml(upload.startedAt)}`;
  } else {
    meta = esc(t("waiting"));
  }

  item.innerHTML =
    `<div class="doc-item-sender">${esc(upload.name)}</div>` +
    `<div class="doc-item-meta">${meta}</div>`;

  const close = item.querySelector(".pending-close");
  if (close) {
    close.addEventListener("click", () => {
      removeUpload(upload);
      renderList(getFilteredDocs());
    });
  }
  return item;
}

function renderList(filtered) {
  const groups = groupDocs(filtered, groupBy);
  const body = document.getElementById("list-body");
  body.innerHTML = "";

  uploads.forEach(upload => body.appendChild(renderPendingItem(upload)));

  if (filtered.length === 0) {
    if (uploads.length === 0) {
      const msg = document.createElement("div");
      msg.className = "list-empty";
      msg.textContent = docs.length === 0 ? t("nothingUploaded") : t("noMatches");
      body.appendChild(msg);
    }
    return;
  }

  groups.forEach(group => {
    if (group.label) {
      const heading = document.createElement("div");
      heading.className = "group-heading";
      heading.textContent = group.label + " (" + group.items.length + ")";
      body.appendChild(heading);
    }
    group.items.forEach(doc => {
      const item = document.createElement("div");
      item.className = "doc-item" +
        (doc.status !== "done" ? " busy" : "") +
        (doc.actionRequired ? " action-required" : "") +
        (doc.id === selectedId ? " selected" : "");
      item.innerHTML =
        `<div class="doc-item-sender">${esc(doc.status === "done" ? doc.sender : doc.fileName)}</div>` +
        `<div class="doc-item-meta">${statusMeta(doc)}</div>`;
      item.addEventListener("click", () => selectDoc(doc.id));
      body.appendChild(item);
    });
  });
}

const COPY_ICON = `<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="9" y="9" width="12" height="12" rx="2"/><path d="M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1"/></svg>`;
const REFRESH_ICON = `<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="23 4 23 10 17 10"/><path d="M20.49 15a9 9 0 1 1-2.12-9.36L23 10"/></svg>`;
const TRASH_ICON = `<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="3 6 5 6 21 6"/><path d="M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6"/><path d="M10 11v6"/><path d="M14 11v6"/><path d="M9 6V4a1 1 0 0 1 1-1h4a1 1 0 0 1 1 1v2"/></svg>`;
const CHECK_ICON = `<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="20 6 9 17 4 12"/></svg>`;

function field(label, value, copyValue) {
  label = esc(label);
  if (!value) return `<dt>${label}</dt><dd class="na">-</dd>`;

  const copyBtn = copyValue
    ? `<button class="copy-btn" data-copy="${esc(copyValue)}" title="${esc(t("copy"))}" aria-label="${esc(t("copy"))}">${COPY_ICON}</button>`
    : "";
  return `<dt>${label}</dt><dd><span>${esc(value)}</span>${copyBtn}</dd>`;
}

function originalView(doc) {
  const originalUrl = `/api/documents/${encodeURIComponent(doc.id)}/original`;
  const media = doc.originalPath.toLowerCase().endsWith(".pdf")
    ? `<iframe class="original-frame" src="${originalUrl}" title="Original"></iframe>`
    : `<img class="original-image" src="${originalUrl}" alt="Original">`;
  return `${media}
    <a class="original-link" href="${originalUrl}" target="_blank" rel="noopener">${esc(t("openOriginal"))}</a>`;
}

function deleteButtonHtml() {
  return `<button class="delete-btn" title="${esc(t("delete"))}" aria-label="${esc(t("delete"))}">${TRASH_ICON}</button>`;
}

function reprocessButtonHtml() {
  return `<button class="reprocess-btn" title="${esc(t("reprocess"))}" aria-label="${esc(t("reprocess"))}">${REFRESH_ICON}</button>`;
}

function wireReprocessButton(panel, doc) {
  const btn = panel.querySelector(".reprocess-btn");
  if (btn) btn.addEventListener("click", () => reprocessDocument(doc.id));
}

function wireDeleteButton(panel, doc) {
  const deleteBtn = panel.querySelector(".delete-btn");
  let confirmTimer = null;
  deleteBtn.addEventListener("click", async () => {
    if (!deleteBtn.classList.contains("confirm")) {
      deleteBtn.classList.add("confirm");
      deleteBtn.innerHTML = `${TRASH_ICON}<span>${esc(t("confirmDelete"))}</span>`;
      confirmTimer = setTimeout(() => {
        deleteBtn.classList.remove("confirm");
        deleteBtn.innerHTML = TRASH_ICON;
      }, 3000);
      return;
    }
    clearTimeout(confirmTimer);
    await deleteDocument(doc.id);
  });
}

function renderBusyDetail(doc) {
  const panel = document.getElementById("detail-panel");
  panel.innerHTML = `
    <div class="detail-head">
      <div class="detail-head-row">
        <div>
          <div class="detail-sender">${esc(doc.fileName)}</div>
          <div class="detail-type-date">${statusMeta(doc)}</div>
        </div>
        <div class="detail-actions">
          ${doc.status === "failed" ? reprocessButtonHtml() : ""}
          ${deleteButtonHtml()}
        </div>
      </div>
    </div>

    <div class="section">
      ${originalView(doc)}
    </div>
  `;
  wireReprocessButton(panel, doc);
  wireDeleteButton(panel, doc);
}

function renderDetail(doc) {
  renderedDetailKey = doc.id + "|" + doc.status + "|" + doc.actionRequired;
  if (doc.status !== "done") {
    renderBusyDetail(doc);
    return;
  }

  const panel = document.getElementById("detail-panel");

  const actionHtml = doc.actionRequired
    ? `<button class="action-badge" data-action="false" title="${esc(t("removeAction"))}">${esc(t("actionRequired"))} &#x2715;</button>`
    : `<button class="action-add" data-action="true">+ ${esc(t("actionRequired"))}</button>`;

  const summaryHtml = doc.summary
    ? `<div class="summary-text">${esc(doc.summary)}</div>`
    : `<div class="summary-text na">${esc(t("noSummary"))}</div>`;

  let appointmentsHtml = "";
  if (doc.appointments.length > 0) {
    const items = doc.appointments.map(t =>
      `<li><span class="t-date">${esc(t.date)}</span><span class="t-subject">${esc(t.subject)}</span></li>`
    ).join("");
    appointmentsHtml = `
      <div class="section">
        <div class="section-title">${esc(t("appointments"))}</div>
        <ul class="appointments-list">${items}</ul>
      </div>`;
  }

  const conf = doc.ocrConfidence != null ? Math.round(doc.ocrConfidence) + " %" : "-";
  const ocrHtml = doc.ocrText
    ? `<pre class="ocr-text">${esc(doc.ocrText)}</pre>`
    : `<div class="ocr-text na">${esc(t("noText"))}</div>`;

  const viewHtml = detailView === "original"
    ? originalView(doc)
    : `<div class="conf-note">${esc(t("ocrAccuracy"))}: ${conf}</div>
       ${ocrHtml}`;

  panel.innerHTML = `
    <div class="detail-head">
      <div class="detail-head-row">
        <div>
          <div class="detail-sender">${esc(doc.sender)}</div>
          <div class="detail-type-date">${esc(doc.type)} &middot; ${esc(t("received"))} ${esc(doc.dateDisplay)}</div>
        </div>
        <div class="detail-actions">
          ${reprocessButtonHtml()}
          ${deleteButtonHtml()}
        </div>
      </div>
      ${actionHtml}
    </div>

    <div class="section">
      <div class="section-title">${esc(t("summary"))}</div>
      ${summaryHtml}
    </div>

    <div class="section">
      <div class="section-title">${esc(t("fields"))}</div>
      <dl class="field-list">
        ${field(t("docDate"), doc.docDate)}
        ${field(t("amount"), doc.amount ? doc.amount + " EUR" : null, doc.amount)}
        ${field(t("iban"), doc.iban, doc.iban)}
        ${field(t("invoiceNumber"), doc.invoiceNumber, doc.invoiceNumber)}
      </dl>
    </div>

    ${appointmentsHtml}

    <div class="section">
      <div class="view-tabs">
        <button class="view-tab${detailView === "original" ? " active" : ""}" data-view="original">${esc(t("original"))}</button>
        <button class="view-tab${detailView === "text" ? " active" : ""}" data-view="text">${esc(t("fullText"))}</button>
      </div>
      ${viewHtml}
    </div>
  `;

  const actionBtn = panel.querySelector("[data-action]");
  actionBtn.addEventListener("click", () => setActionRequired(doc.id, actionBtn.dataset.action === "true"));

  wireReprocessButton(panel, doc);
  wireDeleteButton(panel, doc);

  panel.querySelectorAll(".copy-btn").forEach(btn =>
    btn.addEventListener("click", async () => {
      try {
        await navigator.clipboard.writeText(btn.dataset.copy);
      } catch {
        return;
      }
      btn.innerHTML = CHECK_ICON;
      btn.classList.add("copied");
      setTimeout(() => {
        btn.innerHTML = COPY_ICON;
        btn.classList.remove("copied");
      }, 1500);
    }));

  panel.querySelectorAll(".view-tab").forEach(btn =>
    btn.addEventListener("click", () => {
      detailView = btn.dataset.view;
      renderDetail(doc);
    }));
}

function updateResultCount(filtered) {
  document.getElementById("result-count").textContent =
    t("resultCount", { count: filtered.length, total: docs.length });
}

function applyFilters() {
  const filtered = getFilteredDocs();
  updateResultCount(filtered);

  const ids = new Set(filtered.map(d => d.id));
  if (!ids.has(selectedId)) {
    selectedId = filtered.length > 0 ? filtered[0].id : null;
  }

  renderList(filtered);

  if (selectedId !== null) {
    const doc = docs.find(d => d.id === selectedId);
    if (doc && renderedDetailKey !== doc.id + "|" + doc.status + "|" + doc.actionRequired) renderDetail(doc);
  } else {
    renderedDetailKey = null;
    document.getElementById("detail-panel").innerHTML =
      `<p class="detail-empty">${esc(docs.length === 0 ? t("nothingUploaded") : t("noSelection"))}</p>`;
  }
}

function selectDoc(id) {
  selectedId = id;
  renderList(getFilteredDocs());
  const doc = docs.find(d => d.id === id);
  if (doc) renderDetail(doc);
}

async function setActionRequired(id, value) {
  const response = await fetch(`/api/documents/${encodeURIComponent(id)}`, {
    method: "PATCH",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ actionRequired: value })
  });
  if (!response.ok) {
    setStatus(t("saveFailed"));
    return;
  }
  await loadDocuments();
}

async function reprocessDocument(id) {
  const response = await fetch(`/api/documents/${encodeURIComponent(id)}/reprocess`, { method: "POST" });
  if (!response.ok) {
    setStatus(t("reprocessFailed"));
    return;
  }
  await loadDocuments();
}

async function deleteDocument(id) {
  const response = await fetch(`/api/documents/${encodeURIComponent(id)}`, { method: "DELETE" });
  if (!response.ok && response.status !== 404) {
    setStatus(t("deleteFailed"));
    return;
  }

  const ordered = groupDocs(getFilteredDocs(), groupBy).flatMap(g => g.items).map(d => d.id);
  const index = ordered.indexOf(id);
  selectedId = ordered[index + 1] ?? ordered[index - 1] ?? null;

  await loadDocuments();
  setStatus(t("deleted"));
}

const ERROR_KEYS = {
  ocr_unavailable: "errorOcrUnavailable",
  ocr_failed: "errorOcrFailed",
  processing_failed: "errorProcessingFailed"
};

async function uploadErrorText(response) {
  const body = await response.json().catch(() => ({}));
  const key = ERROR_KEYS[body.error];
  return key ? t(key) : t("uploadFailed") + " (" + response.status + ")";
}

function setStatus(text) {
  document.getElementById("status").textContent = text || "";
}

async function loadDocuments() {
  const response = await fetch("/api/documents");
  if (!response.ok) throw new Error("HTTP " + response.status);
  const data = await response.json();
  docs = data.map(mapDoc);
  populateFilters();
  applyFilters();
  schedulePoll();
}

function schedulePoll() {
  if (pollTimer || !docs.some(isBusy)) return;
  pollTimer = setTimeout(async () => {
    pollTimer = null;
    try {
      await loadDocuments();
    } catch {
      schedulePoll();
    }
  }, 3000);
}

const searchInput = document.getElementById("search-input");
searchInput.addEventListener("input", () => {
  document.getElementById("search-clear").classList.toggle("visible", searchInput.value.length > 0);
  applyFilters();
});
document.getElementById("search-clear").addEventListener("click", () => {
  searchInput.value = "";
  document.getElementById("search-clear").classList.remove("visible");
  applyFilters();
});

["filter-type", "filter-year", "filter-action"].forEach(id =>
  document.getElementById(id).addEventListener("change", applyFilters));

document.querySelectorAll("#group-by .segment").forEach(btn =>
  btn.addEventListener("click", () => {
    groupBy = btn.dataset.group;
    document.querySelectorAll("#group-by .segment").forEach(b => b.classList.toggle("active", b === btn));
    applyFilters();
  }));

function isSupported(file) {
  return file.type.startsWith("image/") || file.type === "application/pdf";
}

function removeUpload(upload) {
  uploads = uploads.filter(u => u !== upload);
}

function summaryText(summary) {
  const parts = [];
  if (summary.added) parts.push(t("added", { count: summary.added }));
  if (summary.duplicates) parts.push(t(summary.duplicates === 1 ? "duplicate" : "duplicates", { count: summary.duplicates }));
  if (summary.failed) parts.push(t("failed", { count: summary.failed }));
  return parts.join(", ");
}

function addUploads(files) {
  for (const file of files) {
    const supported = isSupported(file);
    uploads.push({
      id: nextUploadId++,
      file: file,
      name: file.name,
      state: supported ? "waiting" : "error",
      error: supported ? null : t("unsupportedType"),
      startedAt: null
    });
  }
  renderList(getFilteredDocs());
  processUploads();
}

async function processUploads() {
  if (uploadRunning) return;
  uploadRunning = true;
  setStatus("");
  const summary = { added: 0, duplicates: 0, failed: 0 };

  while (true) {
    const upload = uploads.find(u => u.state === "waiting");
    if (!upload) break;

    upload.state = "running";
    upload.startedAt = Date.now();
    renderList(getFilteredDocs());

    try {
      const data = new FormData();
      data.append("file", upload.file);
      const response = await fetch("/api/documents", { method: "POST", body: data });

      if (response.status === 202) {
        summary.added++;
        removeUpload(upload);
        selectedId = null; // let the newest land on top and get selected
      } else if (response.status === 409) {
        summary.duplicates++;
        removeUpload(upload);
      } else {
        summary.failed++;
        upload.state = "error";
        upload.error = await uploadErrorText(response);
      }
    } catch {
      summary.failed++;
      upload.state = "error";
      upload.error = t("uploadFailed");
    }

    try {
      await loadDocuments();
    } catch {
      renderList(getFilteredDocs());
    }
  }

  uploadRunning = false;
  setStatus(summaryText(summary));
}

const fileInput = document.getElementById("file-input");
const uploadBtn = document.getElementById("upload-btn");
uploadBtn.addEventListener("click", () => fileInput.click());
fileInput.addEventListener("change", () => {
  addUploads([...fileInput.files]);
  fileInput.value = "";
});

const dropOverlay = document.getElementById("drop-overlay");
let dragDepth = 0;

window.addEventListener("dragenter", e => {
  if (!e.dataTransfer.types.includes("Files")) return;
  e.preventDefault();
  dragDepth++;
  dropOverlay.classList.add("visible");
});
window.addEventListener("dragleave", () => {
  dragDepth = Math.max(0, dragDepth - 1);
  if (dragDepth === 0) dropOverlay.classList.remove("visible");
});
window.addEventListener("dragover", e => e.preventDefault());
window.addEventListener("drop", e => {
  e.preventDefault();
  dragDepth = 0;
  dropOverlay.classList.remove("visible");
  if (e.dataTransfer.files.length) addUploads([...e.dataTransfer.files]);
});

async function init() {
  await loadConfig();
  applyTexts();
  setInterval(updateElapsed, 1000);
  try {
    await loadDocuments();
  } catch {
    document.getElementById("detail-panel").innerHTML =
      `<p class="detail-empty">${esc(t("loadFailed"))}</p>`;
  }
}

init();
