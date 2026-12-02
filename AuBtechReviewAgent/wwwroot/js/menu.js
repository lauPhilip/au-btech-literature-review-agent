// The phone menu of the header is a <details data-menu>, which opens and closes without a script. This file only
// adds what a <details> lacks: Escape closes an open menu and gives the focus back to its button, and a click
// outside it closes it. It is a file, not an inline script, because the Content-Security-Policy allows only
// scripts from this site. A page without this file still has a working menu; it just does not close on Escape.
(function () {
    'use strict';

    function open() { return document.querySelectorAll('details[data-menu][open]'); }

    document.addEventListener('keydown', function (e) {
        if (e.key !== 'Escape') return;
        var menus = open();
        for (var i = 0; i < menus.length; i++) {
            menus[i].removeAttribute('open');
            var summary = menus[i].querySelector('summary');
            if (summary) summary.focus();
        }
    });

    document.addEventListener('click', function (e) {
        var menus = open();
        for (var i = 0; i < menus.length; i++) {
            if (!menus[i].contains(e.target)) menus[i].removeAttribute('open');
        }
    });
})();
