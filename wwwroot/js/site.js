'use strict';

const bulk = document.querySelector('#bulk');
const selectedCount = () => document.querySelectorAll('input[name=ids]:checked').length;

if (bulk) {
    const all = document.querySelector('#all');
    const boxes = document.querySelectorAll('input[name=ids]:enabled');

    function refresh() {
        const count = selectedCount();
        const over = count > Number(bulk.dataset.limit);
        all.checked = count > 0 && count === boxes.length;
        all.indeterminate = count > 0 && count < boxes.length;
        document.querySelector('#count').textContent =
            count + ' selected' + (over ? ' · limit ' + bulk.dataset.limit : '');
        bulk.querySelector('button').disabled = !count || over;
    }

    all.onchange = () => {
        boxes.forEach(box => box.checked = all.checked);
        refresh();
    };
    boxes.forEach(box => box.onchange = refresh);
    refresh();
}

// The browser posts the original string values, even for 19-digit SQL IDs.
document.querySelectorAll('form.mock').forEach(form => {
    form.onsubmit = event => {
        const target = form === bulk ? selectedCount() + ' selected invoices' : 'invoice ' + form.dataset.invoice;
        if (!window.confirm('Run a mock POST for ' + target + '? No data will be sent to Oracle.')) {
            event.preventDefault();
            return;
        }
        document.querySelectorAll('form.mock button').forEach(button => button.disabled = true);
        form.querySelector('button').textContent = 'Processing…';
    };
});

window.addEventListener('pageshow', event => {
    if (event.persisted) location.reload();
});
