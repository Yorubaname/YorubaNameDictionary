// Festive season: a Yorùbá greeting on the home page, and confetti on a full-page canvas that ignores clicks.
// The period is set on the script tag, both days included, and repeats every year:
//   <script src="~/js/festive.js" data-from="12-01" data-to="01-06" defer></script>
// Website and Words.Website each carry a copy of this file: keep them identical.
(function () {
    'use strict';

    var script = document.currentScript;
    var now = new Date();

    function isInPeriod(from, to) {
        var today = ('0' + (now.getMonth() + 1)).slice(-2) + '-' + ('0' + now.getDate()).slice(-2);
        // A period such as 12-01 to 01-06 runs over the new year.
        return from <= to ? today >= from && today <= to : today >= from || today <= to;
    }

    var monthDay = /^\d\d-\d\d$/;
    var from = script && script.getAttribute('data-from');
    var to = script && script.getAttribute('data-to');
    if (!monthDay.test(from) || !monthDay.test(to) || !isInPeriod(from, to)) {
        return;
    }

    // The page renders the greeting hidden, with the Christmas text; January shows the new year text.
    var greeting = document.getElementById('festive-greeting');
    if (greeting) {
        if (now.getMonth() === 0) {
            greeting.textContent = greeting.getAttribute('data-new-year');
        }
        greeting.hidden = false;
    }

    if (!window.matchMedia || window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
        return;
    }

    var canvas = document.createElement('canvas');
    var context = canvas.getContext('2d');
    if (!context) {
        return;
    }
    canvas.id = 'festive-confetti';
    canvas.className = 'hidden-print d-print-none';
    canvas.setAttribute('aria-hidden', 'true');
    // Above the page content, below the sticky header, menus and popups.
    canvas.style.cssText = 'position:fixed;top:0;left:0;width:100%;height:100%;pointer-events:none;z-index:900';

    var COLOURS = ['#e0a82e', '#2f9e5b', '#d6453d'];
    var MAX_PIECES = 60;
    var PIXELS_PER_PIECE = 18000; // fewer pieces on smaller screens
    var width, height, pieces = [], lastTime = null;

    function createPiece(y) {
        return {
            x: Math.random() * width,
            y: y,
            width: 5 + Math.random() * 4,
            height: 3 + Math.random() * 3,
            colour: COLOURS[Math.floor(Math.random() * COLOURS.length)],
            speed: 30 + Math.random() * 45, // pixels per second
            sway: 8 + Math.random() * 16,
            spin: 0.5 + Math.random() * 1.5,
            phase: Math.random() * Math.PI * 2
        };
    }

    function resize() {
        var ratio = Math.min(window.devicePixelRatio || 1, 2);
        width = window.innerWidth;
        height = window.innerHeight;
        canvas.width = width * ratio;
        canvas.height = height * ratio;
        context.setTransform(ratio, 0, 0, ratio, 0, 0);

        var count = Math.min(MAX_PIECES, Math.round(width * height / PIXELS_PER_PIECE));
        pieces.length = Math.min(pieces.length, count);
        while (pieces.length < count) {
            pieces.push(createPiece(Math.random() * height));
        }
    }

    // Browsers stop calling this while the tab is hidden, so the confetti pauses by itself.
    function draw(time) {
        var seconds = lastTime === null ? 0 : Math.min((time - lastTime) / 1000, 0.1);
        lastTime = time;
        context.clearRect(0, 0, width, height);

        for (var i = 0; i < pieces.length; i++) {
            var piece = pieces[i];
            piece.y += piece.speed * seconds;
            piece.phase += seconds;
            if (piece.y - piece.width > height || piece.x > width) {
                piece = pieces[i] = createPiece(-10);
            }
            context.save();
            context.translate(piece.x + Math.sin(piece.phase) * piece.sway, piece.y);
            context.rotate(piece.phase * piece.spin);
            // Squashing the piece makes it look like it tumbles.
            context.scale(1, 0.35 + 0.65 * Math.abs(Math.cos(piece.phase * 2)));
            context.fillStyle = piece.colour;
            context.fillRect(-piece.width / 2, -piece.height / 2, piece.width, piece.height);
            context.restore();
        }
        window.requestAnimationFrame(draw);
    }

    document.body.appendChild(canvas);
    resize();
    window.addEventListener('resize', resize);
    window.requestAnimationFrame(draw);
})();
