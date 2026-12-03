// Page helpers for every page (served by the app itself, so the strict Content-Security-Policy allows it).
// setTitle: updates the tab's title as the run goes. scrollTo: brings a citation into view when the reader steps through the citations that need attention.
window.traceableReview = {
    // setTitle: the tab's title while a page is open (the head is rendered once, so a page tells the browser itself).
    setTitle: function (text) {
        document.title = text;
        return true;
    },
    scrollTo: function (id) {
        const el = document.getElementById(id);
        if (!el) return false;
        el.scrollIntoView({ behavior: 'smooth', block: 'center' });
        el.focus({ preventScroll: true });
        return true;
    },
    // revealOnSmallScreens: after "Start review" on a phone, where the run panel sits below the form,
    // scroll it into view so the reviewer sees the run begin. On wide screens both are already visible.
    revealOnSmallScreens: function (id) {
        if (window.matchMedia('(min-width: 1024px)').matches) return false;
        const el = document.getElementById(id);
        if (!el) return false;
        el.scrollIntoView({ behavior: 'smooth', block: 'start' });
        return true;
    },
    // focus: moves keyboard focus to an element, e.g. the first field with a problem.
    focus: function (id) {
        const el = document.getElementById(id);
        if (!el) return false;
        el.focus();
        return true;
    },
    // trapFocus / releaseFocus: keeps Tab inside a dialog while it is open (WCAG 2.4.3), and puts focus back
    // on the element that opened it when it closes.
    trapFocus: function (id) {
        const box = document.getElementById(id);
        if (!box) return false;
        window.traceableReview._opener = document.activeElement;
        const selector = 'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';
        box._trap = function (e) {
            if (e.key !== 'Tab') return;
            const items = Array.from(box.querySelectorAll(selector)).filter(x => x.offsetParent !== null);
            if (items.length === 0) return;
            const first = items[0], last = items[items.length - 1];
            if (e.shiftKey && document.activeElement === first) { last.focus(); e.preventDefault(); }
            else if (!e.shiftKey && document.activeElement === last) { first.focus(); e.preventDefault(); }
        };
        box.addEventListener('keydown', box._trap);
        const firstField = box.querySelector('input, select, textarea, button');
        if (firstField) firstField.focus();
        return true;
    },
    // copyText: puts text on the clipboard (used for the statement on AI use); false when the browser refuses.
    copyText: async function (text) {
        try { await navigator.clipboard.writeText(text); return true; } catch { return false; }
    },
    // print: opens the browser's print window, where "Save as PDF" gives a PDF of the report.
    print: function () { window.print(); return true; },
    // A draft of the review form, kept in this browser only (localStorage), so closing the tab does not lose it.
    // Never contains API keys. Returns null when storage is unavailable (private window, blocked storage).
    loadDraft: function () {
        try { return window.localStorage.getItem('traceable-review-draft'); } catch { return null; }
    },
    saveDraft: function (json) {
        try { window.localStorage.setItem('traceable-review-draft', json); return true; } catch { return false; }
    },
    clearDraft: function () {
        try { window.localStorage.removeItem('traceable-review-draft'); return true; } catch { return false; }
    },
    // Edit keys: the browser that started a run keeps its key here, and only that browser can change the run
    // (delete it, submit its screening review, check a citation again). The key is never shown on the page.
    // Keys older than 30 days are dropped; runs are deleted long before that.
    // A run id can come from the address (the widget's link, #925), so it must be a GUID and is kept through a Map, never as a
    // property name of a plain object.
    saveEditKey: function (runId, key) {
        if (!/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/.test(runId)) return false;
        try {
            const cutoff = Date.now() - 30 * 24 * 3600 * 1000;
            const kept = new Map(Object.entries(JSON.parse(window.localStorage.getItem('traceable-edit-keys') || '{}'))
                .filter(([, entry]) => entry && entry.t >= cutoff));
            kept.set(runId, { k: key, t: Date.now() });
            window.localStorage.setItem('traceable-edit-keys', JSON.stringify(Object.fromEntries(kept)));
            return true;
        } catch { return false; }
    },
    getEditKey: function (runId) {
        try {
            const all = JSON.parse(window.localStorage.getItem('traceable-edit-keys') || '{}');
            return all[runId] ? all[runId].k : null;
        } catch { return null; }
    },
    forgetEditKey: function (runId) {
        try {
            const all = JSON.parse(window.localStorage.getItem('traceable-edit-keys') || '{}');
            delete all[runId];
            window.localStorage.setItem('traceable-edit-keys', JSON.stringify(all));
            return true;
        } catch { return false; }
    },
    // copyLink: puts the address of the current page on the clipboard.
    copyLink: async function () {
        try { await navigator.clipboard.writeText(window.location.href); return true; } catch { return false; }
    },
    // Browser notifications for a finished run: only when the person asked for them, and only while the tab is
    // in the background (in the foreground the page itself shows it).
    notifyPermission: function () {
        return ('Notification' in window) ? Notification.permission : 'unsupported';
    },
    requestNotify: async function () {
        if (!('Notification' in window)) return 'unsupported';
        try { return await Notification.requestPermission(); } catch { return Notification.permission; }
    },
    notifyDone: function (title, body) {
        if (!('Notification' in window) || Notification.permission !== 'granted' || !document.hidden) return false;
        try {
            const n = new Notification(title, { body: body, icon: 'favicon.png', tag: 'traceable-run' });
            n.onclick = function () { window.focus(); n.close(); };
            return true;
        } catch { return false; }
    },
    releaseFocus: function () {
        const opener = window.traceableReview._opener;
        window.traceableReview._opener = null;
        if (opener && document.body.contains(opener)) opener.focus();
        return true;
    }
};

// The review widget's link to a run carries its edit key as /review/{id}#edit-key=... (issue #925). A browser never sends
// the part after # to a server. This runs before blazor.web.js (App.razor), so the key is kept in this browser's storage
// and taken out of the address before the live connection starts, and the address in the history no longer holds it.
(function () {
    if (window.location.hash.indexOf('#edit-key=') !== 0) return;
    const match = /^#edit-key=([A-Za-z0-9_-]{20,128})$/.exec(window.location.hash);
    const page = /^\/review\/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\/?$/i.exec(window.location.pathname);
    if (match && page) window.traceableReview.saveEditKey(page[1].toLowerCase(), match[1]);
    try { history.replaceState(history.state, '', window.location.pathname + window.location.search); } catch { /* the key stays in the address */ }
})();

// "Skip to content": move focus to the page's main region. Handled here because the page has <base href="/">,
// so a plain href="#main" would navigate to the home page instead of jumping within this one.
document.addEventListener('click', function (e) {
    const link = e.target.closest && e.target.closest('[data-skip-to]');
    if (!link) return;
    const target = document.getElementById(link.getAttribute('data-skip-to'));
    if (!target) return;
    e.preventDefault();
    if (!target.hasAttribute('tabindex')) target.setAttribute('tabindex', '-1');
    target.focus();
    target.scrollIntoView({ block: 'start' });
});

// Escape hides an open term explanation (WCAG 1.4.13: extra content on hover or focus can be dismissed).
document.addEventListener('keydown', function (e) {
    if (e.key !== 'Escape') return;
    const term = document.activeElement && document.activeElement.closest && document.activeElement.closest('.ui-term');
    if (term) term.blur();
    document.querySelectorAll('.ui-term:hover').forEach(function (t) {
        t.classList.add('ui-term-dismissed');
        t.addEventListener('mouseleave', function () { t.classList.remove('ui-term-dismissed'); }, { once: true });
    });
});

// The contents list beside a report (Components/Paper/ReportContents.razor). A link jumps to its section inside the
// content area, which is what scrolls; like the skip link, a bare "#id" would leave the page because of <base href="/">.
// Registered in the capture phase, so it runs before Blazor's own link handling sees the click.
document.addEventListener('click', function (e) {
    const link = e.target.closest && e.target.closest('[data-jump-to]');
    if (!link || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
    const target = document.getElementById(link.getAttribute('data-jump-to'));
    if (!target) return;
    e.preventDefault();
    e.stopPropagation();
    const still = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    target.scrollIntoView({ behavior: still ? 'auto' : 'smooth', block: 'start' });
    if (!target.hasAttribute('tabindex')) target.setAttribute('tabindex', '-1');
    target.focus({ preventScroll: true });
    history.replaceState(history.state, '', link.getAttribute('href'));
}, true);

// Marks the section in view in the contents list with aria-current="location": the last section whose top has
// passed the upper part of the content area. Runs on any scroll (the content area scrolls, not the window).
(function () {
    let queued = false;
    function mark() {
        queued = false;
        const nav = document.querySelector('[data-report-contents]');
        if (!nav) return;
        const sections = document.querySelectorAll('[data-report-section]');
        if (sections.length === 0) return;
        let current = sections[0].id;
        for (const section of sections) {
            if (section.getBoundingClientRect().top <= 140) current = section.id; else break;
        }
        nav.querySelectorAll('[data-jump-to]').forEach(function (a) {
            if (a.getAttribute('data-jump-to') === current) a.setAttribute('aria-current', 'location');
            else a.removeAttribute('aria-current');
        });
    }
    function queue() { if (!queued) { queued = true; requestAnimationFrame(mark); } }
    document.addEventListener('scroll', queue, true);
    window.addEventListener('resize', queue);
    window.addEventListener('load', function () { setTimeout(mark, 300); });
})();

// Copy buttons on code blocks (Components/Layout/CodeBlock.razor) and the report's Cite button
// (Components/Paper/ArticleFront.razor): data-copy names the element whose text is copied. A button with
// data-copy-label keeps its icon and changes only its [data-copy-text] part. Delegated from the document, so it works
// on pages without a live connection and needs no inline script.
document.addEventListener('click', async function (e) {
    const button = e.target.closest && e.target.closest('[data-copy]');
    if (!button) return;
    const id = button.getAttribute('data-copy');
    const source = document.getElementById(id);
    if (!source) return;
    const copied = await window.traceableReview.copyText(source.textContent.trim());
    const status = document.querySelector('[data-copy-status="' + CSS.escape(id) + '"]');
    const label = button.getAttribute('data-copy-label');
    const part = label !== null ? button.querySelector('[data-copy-text]') : null;
    const target = part || button;
    target.textContent = copied ? 'Copied' : 'Copy failed';
    if (status) status.textContent = copied ? 'Copied to the clipboard.' : 'Copying is not allowed here. Select the text and copy it by hand.';
    clearTimeout(button._copyReset);
    button._copyReset = setTimeout(function () { target.textContent = label !== null ? label : 'Copy'; if (status) status.textContent = ''; }, 2500);
});

// The report's PDF button (data-print): opens the print window, where "Save as PDF" gives the PDF.
document.addEventListener('click', function (e) {
    const button = e.target.closest && e.target.closest('[data-print]');
    if (!button) return;
    e.preventDefault();
    window.print();
});

// An open citation (Components/Paper/CitedProse.razor) closes with a click anywhere outside it and with Escape. Both
// press the panel's own Close button, so the page keeps one way of closing and returns focus as before. A click on a
// button, link or field is left to that control (another citation then opens in its place, and Next or a filter in
// the side panel opens its own), so the click that opens a citation can never also close it.
document.addEventListener('click', function (e) {
    const close = document.querySelector('[data-citation-close]');
    if (!close || e.button !== 0 || !e.target.closest) return;
    if (e.target.closest('[data-citation-panel], button, a, input, textarea, select, summary, label, [role="button"], [contenteditable]')) return;
    if (!document.contains(e.target)) return;
    close.click();
});

document.addEventListener('keydown', function (e) {
    if (e.key !== 'Escape' || e.defaultPrevented) return;
    const close = document.querySelector('[data-citation-close]');
    if (!close || (e.target.closest && e.target.closest('[data-citation-panel]'))) return; // the panel handles its own Escape
    close.click();
});
