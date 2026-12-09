// Super Admin - small page helpers (no framework).
(function () {
    var root = document.documentElement;
    var sa = window.sa = window.sa || {};

    // ---- Toasts -----------------------------------------------------------
    // sa.toast('Saved.')  /  sa.toast('Could not save.', 'error')
    var toastBox = function () {
        var box = document.querySelector('.toasts');
        if (!box) { box = document.createElement('div'); box.className = 'toasts'; document.body.appendChild(box); }
        return box;
    };
    var autoHide = function (t) {
        setTimeout(function () { t.classList.add('gone'); setTimeout(function () { t.remove(); }, 450); }, 5000);
    };
    sa.toast = function (text, kind) {
        var err = kind === 'error';
        var t = document.createElement('div');
        t.className = 'flash toast ' + (err ? 'error' : 'ok');
        t.setAttribute('role', err ? 'alert' : 'status');
        t.textContent = (err ? '⚠ ' : '✓ ') + text;
        if (err) {
            var x = document.createElement('button');
            x.type = 'button'; x.className = 'toast-x'; x.setAttribute('data-toast-close', ''); x.setAttribute('aria-label', 'Close'); x.textContent = '×';
            t.appendChild(x);
        } else autoHide(t);
        toastBox().appendChild(t);
        return t;
    };

    // ---- Confirmation dialog (replaces the browser's confirm box) ----------
    // sa.confirm({ title, text, ok, cancel, danger }) -> Promise<boolean>
    sa.confirm = function (o) {
        o = typeof o === 'string' ? { text: o } : (o || {});
        return new Promise(function (resolve) {
            var back = document.createElement('div');
            back.className = 'dlg-back';
            back.innerHTML =
                '<div class="dlg" role="alertdialog" aria-modal="true" aria-labelledby="dlg-t" aria-describedby="dlg-x">' +
                '<div class="dlg-icon' + (o.danger ? ' danger' : '') + '" aria-hidden="true">' +
                '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M10.3 3.9 1.8 18a2 2 0 0 0 1.7 3h16.9a2 2 0 0 0 1.7-3L13.7 3.9a2 2 0 0 0-3.4 0Z"/><path d="M12 9v4M12 17h.01"/></svg></div>' +
                '<div class="dlg-body"><h2 id="dlg-t"></h2><p id="dlg-x"></p></div>' +
                '<div class="dlg-actions"><button type="button" class="btn ghost" data-no></button><button type="button" class="btn" data-yes></button></div>' +
                '</div>';
            back.querySelector('#dlg-t').textContent = o.title || 'Please confirm';
            back.querySelector('#dlg-x').textContent = o.text || '';
            var yes = back.querySelector('[data-yes]'), no = back.querySelector('[data-no]');
            yes.textContent = o.ok || 'Continue';
            no.textContent = o.cancel || 'Cancel';
            if (o.danger) yes.classList.add('danger');
            var before = document.activeElement;
            var done = function (v) {
                document.removeEventListener('keydown', key, true);
                back.classList.add('gone');
                setTimeout(function () { back.remove(); }, 150);
                if (before && before.focus) try { before.focus({ preventScroll: true }); } catch (e) { }
                resolve(v);
            };
            var key = function (e) {
                if (e.key === 'Escape') { e.preventDefault(); done(false); }
                else if (e.key === 'Tab') {   // keep focus inside the dialog
                    e.preventDefault();
                    (document.activeElement === yes ? no : yes).focus();
                }
            };
            yes.addEventListener('click', function () { done(true); });
            no.addEventListener('click', function () { done(false); });
            back.addEventListener('mousedown', function (e) { if (e.target === back) done(false); });
            document.addEventListener('keydown', key, true);
            document.body.appendChild(back);
            (o.danger ? no : yes).focus();
        });
    };

    // ---- Questions asked before a form is sent ----------------------------
    // data-confirm="text" on a form or its submit button (+ optional data-confirm-title,
    // data-confirm-ok, data-danger); data-confirm-btn = a Reset button; data-advanced="1"
    // = an advanced panel setting; and unsaved edits on other rows of the same page.
    var dirtyOthers = function (f) {
        return Array.prototype.filter.call(document.querySelectorAll('form.dirty'), function (o) {
            return o !== f && (o.getAttribute('method') || '').toLowerCase() === 'post';
        });
    };
    var questionsFor = function (f, btn) {
        var q = [];
        var src = btn && btn.hasAttribute('data-confirm') ? btn : (f.hasAttribute('data-confirm') ? f : null);
        if (src) q.push({
            title: src.getAttribute('data-confirm-title') || 'Please confirm',
            text: src.getAttribute('data-confirm'),
            ok: src.getAttribute('data-confirm-ok') || 'Continue',
            danger: src.hasAttribute('data-danger')
        });
        if (btn && btn.hasAttribute('data-confirm-btn')) q.push({
            title: 'Reset to default?',
            text: 'This value will be removed for this company and the panel will go back to its default behaviour.',
            ok: 'Reset', danger: true
        });
        if (f.getAttribute('data-advanced') === '1') {
            var v = f.querySelector('input[name=value]:checked') || f.querySelector('input[name=value]');
            if (v && v.value) q.push({
                title: 'Change an advanced setting?',
                text: 'This setting changes which query, save routine or layout the page uses. If this company\'s data differs, the page may stop working. We recommend testing it on a test company first.',
                ok: 'Apply setting'
            });
        }
        if ((f.getAttribute('method') || '').toLowerCase() === 'post') {
            var others = dirtyOthers(f);
            if (others.length) q.push({
                title: 'Discard other unsaved changes?',
                text: others.length + (others.length === 1 ? ' other row has' : ' other rows have') + ' unsaved changes. They will be lost if only this row is saved.',
                ok: 'Save this row only', danger: true,
                onCancel: function () { others[0].scrollIntoView({ block: 'center' }); }
            });
        }
        return q;
    };
    // Capture phase, so it runs before every other submit handler on the page.
    document.addEventListener('submit', function (e) {
        var f = e.target;
        if (f._saConfirmed) { f._saConfirmed = false; return; }
        var btn = e.submitter && e.submitter.form === f ? e.submitter : null;
        var q = questionsFor(f, btn);
        if (!q.length) return;
        e.preventDefault();
        (function ask(i) {
            if (i >= q.length) {
                f._saConfirmed = true;
                if (f.requestSubmit) f.requestSubmit(btn || undefined); else f.submit();
                return;
            }
            sa.confirm(q[i]).then(function (yes) {
                if (yes) return ask(i + 1);
                if (q[i].onCancel) q[i].onCancel();
                f.dispatchEvent(new CustomEvent('sa:cancel', { bubbles: true }));
            });
        })(0);
    }, true);

    // Light / dark switch. Remembered per browser; storage may be blocked.
    document.addEventListener('click', function (e) {
        var t = e.target.closest('[data-theme-toggle]');
        if (!t) return;
        var dark = root.getAttribute('data-theme') === 'dark' ||
            (!root.getAttribute('data-theme') && window.matchMedia('(prefers-color-scheme: dark)').matches);
        var next = dark ? 'light' : 'dark';
        root.setAttribute('data-theme', next);
        try { localStorage.setItem('sa.theme', next); } catch (err) { }
    });

    // On narrow screens the tab row scrolls - bring the open tab into view.
    var activeTab = document.querySelector('.tabs .tab.active');
    if (activeTab && activeTab.parentElement.scrollWidth > activeTab.parentElement.clientWidth)
        activeTab.parentElement.scrollLeft = activeTab.offsetLeft - 12;

    // Company selector: open the same section for the chosen company.
    var pick = document.querySelector('[data-company-pick]');
    if (pick) pick.addEventListener('change', function () {
        if (!pick.value) return;
        var tab = pick.getAttribute('data-tab') || 'words';
        if (tab === 'rules') tab = 'words';
        window.location.href = '/company/' + encodeURIComponent(pick.value) + '/' + encodeURIComponent(tab);
    });

    // Phone menu.
    document.addEventListener('click', function (e) {
        if (e.target.closest('[data-open-nav]')) document.body.classList.add('nav-open');
        else if (e.target.closest('[data-close-nav]')) document.body.classList.remove('nav-open');
    });
    document.addEventListener('keydown', function (e) {
        if (e.key === 'Escape') document.body.classList.remove('nav-open');
    });

    // Branding: live preview while typing. Only values that would be accepted on
    // save reach the preview (hex colours, plain https/http addresses).
    var brandForm = document.getElementById('brand-form');
    var preview = document.getElementById('brand-preview');
    if (brandForm && preview) {
        var isHex = function (v) { return /^#[0-9A-Fa-f]{6}$/.test(v); };
        var isUrl = function (v) { return /^https?:\/\/[^\s"'<>()]+$/i.test(v); };
        var val = function (name) {
            var el = brandForm.querySelector('[name="' + name + '"]');
            var v = (el.value || '').trim();
            return v || (el.getAttribute('placeholder') === 'Default' ? '' : el.getAttribute('placeholder') || '');
        };
        var update = function () {
            var p = val('primary'), s = val('secondary');
            preview.style.setProperty('--bp-primary', isHex(p) ? p : '#1F5FBF');
            preview.style.setProperty('--bp-secondary', isHex(s) ? s : '#00254E');
            ['primary', 'secondary'].forEach(function (n) {
                var sw = brandForm.querySelector('[data-swatch-for="' + n + '"]');
                if (sw) sw.style.background = isHex(val(n)) ? val(n) : 'transparent';
            });
            var logo = val('logo'), img = preview.querySelector('[data-bp-logo]'), mark = preview.querySelector('[data-bp-mark]');
            if (isUrl(logo)) { if (img.getAttribute('src') !== logo) { img.src = logo; img.hidden = false; mark.hidden = true; } }
            else { img.removeAttribute('src'); img.hidden = true; mark.hidden = false; }
            var bg = val('loginBg'), side = preview.querySelector('[data-bp-side]');
            side.style.backgroundImage = isUrl(bg) ? 'linear-gradient(150deg,rgba(0,0,0,.55),rgba(0,0,0,.35)),url("' + bg + '")' : '';
            preview.querySelector('[data-bp-tagline]').textContent = val('tagline') || 'Sign in to continue';
            document.querySelector('[data-bp-footer]').textContent = val('footer');
            document.querySelector('[data-bp-copyright]').textContent = val('copyright');
        };
        brandForm.addEventListener('input', update);
        // A logo address that does not load shows the company letter instead of a gap.
        var logoImg = preview.querySelector('[data-bp-logo]');
        var showMark = function () { logoImg.hidden = true; preview.querySelector('[data-bp-mark]').hidden = false; };
        logoImg.addEventListener('error', showMark);
        if (logoImg.getAttribute('src') && logoImg.complete && logoImg.naturalWidth === 0) showMark();
        var clear = brandForm.querySelector('[data-clear-brand]');
        if (clear) clear.addEventListener('click', function () {
            sa.confirm({
                title: 'Clear branding?',
                text: 'All branding values for this company will be removed and the panels will return to their default look.',
                ok: 'Clear branding', danger: true
            }).then(function (yes) {
                if (!yes) return;
                brandForm.querySelectorAll('input[name]').forEach(function (i) { if (i.type !== 'hidden') i.value = ''; });
                brandForm.classList.remove('dirty');   // .submit() skips the submit event - no "unsaved" warning for this
                brandForm.submit();
            });
        });
    }

    // "More" on a form-field row opens / closes its extra options.
    document.addEventListener('click', function (e) {
        var b = e.target.closest('[data-more]');
        if (!b) return;
        var g = b.closest('form').querySelector('.more-grid');
        if (!g) return;
        g.hidden = !g.hidden;
        b.setAttribute('aria-expanded', g.hidden ? 'false' : 'true');
        b.classList.toggle('on', !g.hidden);
        if (!g.hidden) { var i = g.querySelector('input'); if (i) i.focus(); }
    });

    var store = {
        get: function (k) { try { return sessionStorage.getItem(k); } catch (e) { return null; } },
        set: function (k, v) { try { sessionStorage.setItem(k, v); } catch (e) { } },
        del: function (k) { try { sessionStorage.removeItem(k); } catch (e) { } }
    };

    // "Show codes": technical names for developers, hidden by default.
    var techBox = document.querySelector('[data-tech-toggle]');
    if (techBox) {
        techBox.checked = root.classList.contains('show-tech');
        techBox.addEventListener('change', function () {
            root.classList.toggle('show-tech', techBox.checked);
            try { localStorage.setItem('sa.tech', techBox.checked ? '1' : '0'); } catch (e) { }
        });
    }

    // Toasts: "saved" goes away by itself, errors stay until closed.
    document.querySelectorAll('[data-toast-auto]').forEach(autoHide);
    document.addEventListener('click', function (e) {
        var x = e.target.closest('[data-toast-close]');
        if (x) x.closest('.toast').remove();
    });

    // Company list: the whole row opens the company.
    document.addEventListener('click', function (e) {
        var tr = e.target.closest('tr[data-href]');
        if (tr && !e.target.closest('a, button, input, select, label')) window.location.href = tr.getAttribute('data-href');
    });

    // Which row a form is: its action + its hidden ids (not the security token).
    var postForms = function () {
        return Array.prototype.filter.call(document.querySelectorAll('form'), function (f) {
            return (f.getAttribute('method') || '').toLowerCase() === 'post' && !/\/account\/logout$/i.test(f.getAttribute('action') || '');
        });
    };
    var signature = function (f) {
        var parts = [f.getAttribute('action') || ''];
        f.querySelectorAll('input[type=hidden]').forEach(function (h) {
            if (h.name && h.name !== '__RequestVerificationToken') parts.push(h.name + '=' + h.value);
        });
        return parts.join('|');
    };

    // Rows typed in but not saved: mark them, and warn before leaving the page.
    var submitting = false;
    postForms().forEach(function (f) {
        var actions = f.querySelector('.actions');
        if (actions && (f.classList.contains('setting') || f.classList.contains('menu-row'))) {
            var note = document.createElement('span');
            note.className = 'dirty-note';
            note.textContent = 'Unsaved changes';
            actions.insertBefore(note, actions.firstChild);
        }
        var mark = function (e) { if (e.target.name && e.target.type !== 'hidden') f.classList.add('dirty'); };
        f.addEventListener('input', mark);
        f.addEventListener('change', mark);
    });
    document.addEventListener('submit', function (e) {
        var f = e.target;
        if (e.defaultPrevented || (f.getAttribute('method') || '').toLowerCase() !== 'post') return;
        submitting = true;
        // Come back to this same row after the page reloads.
        store.set('sa.lastSave', JSON.stringify({ path: location.pathname, y: window.scrollY, sig: signature(f), at: Date.now() }));
    });
    // Runs after the other submit checks (confirm dialogs) - if one cancelled, forget the row.
    document.addEventListener('submit', function (e) { if (e.defaultPrevented) { submitting = false; store.del('sa.lastSave'); } });
    window.addEventListener('beforeunload', function (e) {
        if (submitting) return;
        if (postForms().some(function (f) { return f.classList.contains('dirty'); })) { e.preventDefault(); e.returnValue = ''; }
    });

    // After a save: open the page at the row that was saved and flash it green.
    var last = store.get('sa.lastSave');
    if (last) {
        store.del('sa.lastSave');
        try {
            var s = JSON.parse(last);
            if (s.path === location.pathname && Date.now() - s.at < 60000) {
                var row = postForms().filter(function (f) { return signature(f) === s.sig; })[0];
                var saved = document.querySelector('[data-toast-auto]');
                if (row && (row.classList.contains('setting') || row.classList.contains('menu-row'))) {
                    row.scrollIntoView({ block: 'center' });
                    if (saved) row.classList.add('just-saved');
                } else {
                    window.scrollTo(0, s.y);
                }
            }
        } catch (err) { }
    }

    // "Find on this page" + "Only what is set" above long lists of rows.
    document.querySelectorAll('.list').forEach(function (list) {
        var rows = Array.prototype.filter.call(list.children, function (el) { return el.matches('form.setting, form.menu-row'); });
        if (rows.length < 6) return;
        var anySet = rows.some(function (r) { return r.querySelector('.chip.brand'); });
        var bar = document.createElement('div');
        bar.className = 'findbar';
        bar.innerHTML =
            '<input type="search" class="input" placeholder="Search this page" aria-label="Search this page" />' +
            (anySet ? '<label><input type="checkbox" data-only-set /> Show only values changed for this company</label>' : '') +
            '<span class="faint small" data-find-count></span>';
        // Above the column captions when the list has them.
        var prev = list.previousElementSibling;
        list.parentNode.insertBefore(bar, prev && prev.classList.contains('field-head') ? prev : list);
        var empty = document.createElement('p');
        empty.className = 'find-empty';
        empty.hidden = true;
        empty.textContent = 'No results. Try a different word or clear the search.';
        list.parentNode.insertBefore(empty, list.nextSibling);

        var box = bar.querySelector('input[type=search]'), onlySet = bar.querySelector('[data-only-set]'), count = bar.querySelector('[data-find-count]');
        var textOf = function (r) {
            var t = r.textContent;
            r.querySelectorAll('input:not([type=hidden]), textarea').forEach(function (i) { t += ' ' + (i.value || '') + ' ' + (i.placeholder || ''); });
            return t.toLowerCase();
        };
        var apply = function () {
            var words = box.value.toLowerCase().split(/\s+/).filter(Boolean);
            var shown = 0;
            rows.forEach(function (r) {
                var t = textOf(r);
                var ok = words.every(function (w) { return t.indexOf(w) >= 0; }) &&
                    (!onlySet || !onlySet.checked || r.querySelector('.chip.brand') || r.classList.contains('dirty'));
                r.classList.toggle('hidden-by-find', !ok);
                if (ok) shown++;
            });
            // A group heading stays only if something under it is shown.
            var heads = list.querySelectorAll('.group-head');
            heads.forEach(function (h) {
                var any = false;
                for (var n = h.nextElementSibling; n && !n.classList.contains('group-head'); n = n.nextElementSibling)
                    if (n.matches('form') && !n.classList.contains('hidden-by-find')) { any = true; break; }
                h.classList.toggle('hidden-by-find', !any);
            });
            var head = list.querySelector('.menu-head');
            if (head) head.classList.toggle('hidden-by-find', shown === 0);
            var filtering = words.length > 0 || (onlySet && onlySet.checked);
            count.textContent = filtering ? shown + ' of ' + rows.length + ' shown' : rows.length + ' rows';
            empty.hidden = shown > 0;
        };
        box.addEventListener('input', apply);
        if (onlySet) onlySet.addEventListener('change', apply);
        apply();
    });
})();
