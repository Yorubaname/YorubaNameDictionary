// Festive season: a Yorùbá greeting on the home page, and snowfall on a full-page canvas that ignores clicks.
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
    canvas.id = 'festive-snow';
    canvas.className = 'hidden-print d-print-none';
    canvas.setAttribute('aria-hidden', 'true');
    // Above the page content, below the sticky header, menus and popups.
    canvas.style.cssText = 'position:fixed;top:0;left:0;width:100%;height:100%;pointer-events:none;z-index:900';

    var MAX_FLAKES = 80;
    var PIXELS_PER_FLAKE = 14000; // fewer flakes on smaller screens
    var POINTER_REACH = 110; // pixels around the mouse pointer where flakes drift away
    var POINTER_PUSH = 700; // pixels per second squared, right at the pointer
    var width, height, flakes = [], lastTime = null, pointer = null;

    function createFlake(y) {
        return {
            x: Math.random() * width,
            y: y,
            radius: 1.5 + Math.random() * 2.5,
            speed: 25 + Math.random() * 45, // pixels per second
            sway: 8 + Math.random() * 16,
            phase: Math.random() * Math.PI * 2,
            pushX: 0, // extra speed from the pointer, which fades out
            pushY: 0
        };
    }

    function pushFromPointer(flake, seconds) {
        if (pointer) {
            var dx = flake.x + Math.sin(flake.phase) * flake.sway - pointer.x;
            var dy = flake.y - pointer.y;
            var distance = Math.sqrt(dx * dx + dy * dy);
            if (distance > 0 && distance < POINTER_REACH) {
                var push = POINTER_PUSH * (1 - distance / POINTER_REACH) * seconds / distance;
                flake.pushX += dx * push;
                flake.pushY += dy * push;
            }
        }
        var fade = Math.exp(-3 * seconds);
        flake.pushX *= fade;
        flake.pushY *= fade;
        flake.x += flake.pushX * seconds;
        flake.y += flake.pushY * seconds;
    }

    function resize() {
        var ratio = Math.min(window.devicePixelRatio || 1, 2);
        width = window.innerWidth;
        height = window.innerHeight;
        canvas.width = width * ratio;
        canvas.height = height * ratio;
        context.setTransform(ratio, 0, 0, ratio, 0, 0);

        // Solid pale blue shows on both the white and the dark parts of the pages.
        context.fillStyle = 'rgba(178, 205, 234, 0.9)';

        var count = Math.min(MAX_FLAKES, Math.round(width * height / PIXELS_PER_FLAKE));
        flakes.length = Math.min(flakes.length, count);
        while (flakes.length < count) {
            flakes.push(createFlake(Math.random() * height));
        }
    }

    // Browsers stop calling this while the tab is hidden, so the snow pauses by itself.
    function draw(time) {
        var seconds = lastTime === null ? 0 : Math.min((time - lastTime) / 1000, 0.1);
        lastTime = time;
        context.clearRect(0, 0, width, height);

        for (var i = 0; i < flakes.length; i++) {
            var flake = flakes[i];
            flake.y += flake.speed * seconds;
            flake.phase += seconds;
            pushFromPointer(flake, seconds);
            if (flake.y - flake.radius > height || flake.x > width + 30 || flake.x < -30) {
                flake = flakes[i] = createFlake(-5);
            }
            context.beginPath();
            context.arc(flake.x + Math.sin(flake.phase) * flake.sway, flake.y, flake.radius, 0, Math.PI * 2);
            context.fill();
        }
        window.requestAnimationFrame(draw);
    }

    document.body.appendChild(canvas);
    resize();
    window.addEventListener('resize', resize);
    // Mouse only: flakes moving under a thumb while scrolling would distract.
    document.addEventListener('pointermove', function (event) {
        pointer = event.pointerType === 'mouse' ? { x: event.clientX, y: event.clientY } : null;
    }, { passive: true });
    document.documentElement.addEventListener('pointerleave', function () {
        pointer = null;
    });
    window.requestAnimationFrame(draw);
})();
