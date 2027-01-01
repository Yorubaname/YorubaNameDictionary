(function ($) {
    $.include = function (url) {
        $.ajax({
            url: url,
            async: false,
            success: function (result) {
                document.write(result)
            }
        });
    }
}(jQuery));


/* Execute Callbacks on DomReady */

$(function () {


    <!-- add style to language selector  -->
    $("ul#lang-group>li.active").removeClass("active");
    var selectedLang;
    if (document.cookie.indexOf("lang=") === -1) {
        selectedLang = 'en';
    } else {
        for (i = 0; i < document.cookie.split(";").length; i++) {
            var str = document.cookie.split(";")[i];
            if (str.trim().startsWith("lang=")) {
                var langEntry = str.split("=");
                selectedLang = langEntry[1];
                console.log(selectedLang);
                break;
            }
        }
    }

    $('li#' + selectedLang).addClass("active");

    <!-- Enable all the tooltip -->
    $('[data-toggle="tooltip"]').tooltip();

    <!-- Triggers the search -->
    $('.btn-search').on("click", function (event) {
        event.preventDefault();
        var q = $('#keyboard').val() || "";
        var hostOrigin = window.location.origin;
        window.location.href = hostOrigin + '/entries/?q=' + q;
    });


    /* On large devices only */
    if ($(window).width() > 769) {

        $('.navbar .dropdown').hover(function () {
            $(this).find('.dropdown-menu').first().stop(true, true).delay(250).slideDown();
        }, function () {
            $(this).find('.dropdown-menu').first().stop(true, true).delay(100).slideUp();
        });

        $('.navbar .dropdown > a').click(function () {
            location.href = this.href;
        });

        $('.share a.btn-social').on('click', function (ev) {
            ev.preventDefault();
            if (/(facebook|twitter)/.test(ev.currentTarget.href)) {
                var c = 575,
                    d = 520,
                    e = ($(window).width() - c) / 2,
                    f = ($(window).height() - d) / 2,
                    g = "status=1,width=" + c + ",height=" + d + ",top=" + f + ",left=" + e;
                window.open(ev.currentTarget.href, "Share Yoruba Names", g);
            } else {
                window.open(ev.currentTarget.href);
            }
        });

    }


    /* Play Audio Sound */
    $("#tts-button").on("click", function () {
        var ttsBaseUrl = (window.appConfig && window.appConfig.ttsBaseUrl) || "";
        var wordEntry = $("#word-entry").text().trim();

        if (!ttsBaseUrl || !wordEntry) {
            return;
        }

        if (!ttsBaseUrl.endsWith("/")) {
            ttsBaseUrl += "/";
        }

        var audio = new Audio(ttsBaseUrl + encodeURIComponent(wordEntry));
        audio.play();
    });


    var alert_error = function (error) {
        return '<div class="alert alert-danger alert-dismissible" role="alert">' +
            '<button type="button" class="close" data-dismiss="alert" aria-label="Close"><span aria-hidden="true">×</span></button>'
            + error + '</div>';
    };

    var alert_success = function (message) {
        return '<div class="alert alert-success alert-dismissible" role="alert">' +
            '<button type="button" class="close" data-dismiss="alert" aria-label="Close"><span aria-hidden="true">×</span></button>'
            + message + '</div>';
    };


    /* Submit Name Feedback */
    $('form[name="word_feedback"]').on('submit', function (e) {
        e.preventDefault();
        return $.ajax({
            url: e.currentTarget.action,
            method: e.currentTarget.method,
            contentType: 'application/json',
            data: JSON.stringify({word: $('#wordToFeedback').val(), feedback: $('textarea[name="feedback"]').val()}),
            type: 'json',
            success: function (resp) {
                e.currentTarget.reset();
                $.toast({
                    heading: window.appStrings.feedbackHeading,
                    text: window.appStrings.feedbackThanks,
                    showHideTransition: 'slide',
                    icon: 'success',
                    position: 'top-center'
                });
            },
            error: function (jqXHR) {
                $('.response').html(alert_error(jqXHR.responseJSON.message || jqXHR.responseText)).fadeIn();
            }
        });
    });


    $(function () {

        <!-- Typeahead -->

        var maxSuggestions = 4;
        var searchInputs = $('#search-tph .th');

        function englishFromMatch(text, query) {
            var typed = query.trim().replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
            var match = new RegExp('(^|[^\\p{L}\\p{M}\\p{N}])' + typed, 'iu').exec(text);
            var start = match ? match.index + match[1].length : 0;
            // A match far into the text could be cut off at the end of the line, so the text then starts at the match.
            var longestLeadIn = searchInputs.width() > 500 ? 45 : 18;
            return start > longestLeadIn ? '\u2026' + text.slice(start) : text;
        }

        var names = new Bloodhound({
            datumTokenizer: Bloodhound.tokenizers.whitespace,
            queryTokenizer: Bloodhound.tokenizers.whitespace,
            remote: {
                url: '/api/v1/words/search/suggest?q=%QUERY',
                wildcard: '%QUERY'
            }
        });

        searchInputs.typeahead({
                hint: true,
                highlight: true,
                minLength: 1
            },
            {
                name: 'searchname',
                source: names,
                display: 'word',
                templates: {
                    suggestion: function (entry) {
                        var $suggestion = $('<div>').append($('<span>').text(entry.word));
                        if (entry.english) {
                            $suggestion.addClass('english-suggestion')
                                .append($('<small>').text(englishFromMatch(entry.english, entry._query)));
                        }
                        return $suggestion;
                    }
                },
                // Typeahead 0.11.1 drops async results when the dataset limit equals the result count.
                limit: maxSuggestions * 2
            }
        );
        searchInputs.on('typeahead:select', function (event, entry) {
            window.location.href = '/entries/' + encodeURIComponent(entry.word);
        });

    });


    // puts latest searches, latest addition and most popular in local storage
    $(function () {

        var searches, additions, popular;

        searches = additions = popular = [];

        $("#recent_searches li.recent_entry").each(function () {
            if ($(this).text() !== "") {
                searches.push($(this).text());
            }
        });

        $("#recent_additions li.recent_entry").each(function () {
            if ($(this).text() !== "") {
                additions.push($(this).text());
            }
        });

        $("#recent_popular li.recent_entry").each(function () {
            if ($(this).text() !== "") {
                popular.push($(this).text());
            }
        });

        if (searches && searches.length !== 0) {
            localStorage.setItem("searches", JSON.stringify(searches));
        }

        if (additions && additions.length !== 0) {
            localStorage.setItem("additions", JSON.stringify(additions));
        }

        if (popular && popular.length !== 0) {
            localStorage.setItem("popular", JSON.stringify(popular));
        }

    });


    // used by side bar to show popular names
    $(function () {

        var $ul = $("ul#side_popular"),
            item = JSON.parse(localStorage.getItem("popular") || '[]');

        item.forEach(function (i) {
            $ul.append("<li><a href='/entries/" + i + "'>" + i + "</a></li>");
        });

    });


    // set style for current alphabet whose entry is being displayed
    $(function () {
        var alphabet = location.pathname.split("/").pop();

        if ($(".alphasearch").length !== 0 && alphabet && alphabet.length === 1) {

            $("ul.alphasearch li").filter(function () {
                return $(this).text() === alphabet;
            }).css({"font-size": "36px"});

        }

    });

    /* Submit Name callbacks */
    $(function () {

        // Add GeoLocation Tags Input
        $("select[multiple]").multipleSelect();

        $('#suggestedName').blur(function () {

            var name = $(this).val();

            $.ajax({
                url: '/v1/names/' + name.toLowerCase(),
                type: 'GET',
                contentType: "application/json",
            }).success(function (response) {
                disableSending();
            }).error(function () {
                enableSending();
            });

            var enableSending = function () {
                // update link in error message
                $("#view-entry").attr("href", "");
                // hide error message
                $("#error-msg").hide();
                // enable submit button
                $("#submit-name").prop("disabled", false);
            };

            var disableSending = function () {
                // update link in error message
                $("#view-entry").attr("href", "/entries/" + name);
                // show error message
                $("#error-msg").show();
                // disable submit button
                $("#submit-name").prop("disabled", true);
            }

        });

        $('form#suggest-form').on('submit', function (event) {
            event.preventDefault();

            var suggestedName = {
                name: $('form#suggest-form #miniKeyboard').val(),
                meaning: $('form#suggest-form #suggestedMeaning').val(),
                geoLocation: getGeoLocations(),
                submittedBy: $('form#suggest-form #suggestedEmail').val()
            };

            function getGeoLocations() {
                var geoLocations = [];
                var rawValue = $("form#suggest-form select[multiple]").val();
                for (geoEntry in rawValue) {
                    var geoLocation = {};
                    var splitEntry = rawValue[geoEntry].split(".");
                    geoLocation.region = splitEntry[0];
                    geoLocation.place = splitEntry[1];
                    geoLocations.push(geoLocation);
                }
                return geoLocations;
            }

            $.ajax({
                url: '/v1/suggestions',
                type: 'POST',
                contentType: "application/json",
                data: JSON.stringify(suggestedName),
                dataType: 'json'
            }).done(function () {
                $('form#suggest-form').trigger("reset");
            }).success(function () {
                $('.response').html(alert_success(window.appStrings.wordSubmitted)).fadeIn();
            }).fail(function (jqXHR) {
                $('.response').html(alert_error(jqXHR.responseJSON.message || jqXHR.responseText)).fadeIn();
            });

        });

    });

});

// Consent for optional third-party content, stored in the browser (YDICT-114). YDICT-115's cookie banner is
// meant to read and write the same object, so a visitor is never asked twice:
//   localStorage['yw-consent'] = { "v": 1, "embeds": { "youtube": true, ... } }
window.ywConsent = (function () {
    var KEY = 'yw-consent';
    function read() {
        try {
            var value = JSON.parse(window.localStorage.getItem(KEY) || '{}');
            return value && typeof value === 'object' ? value : {};
        } catch (e) {
            return {};
        }
    }
    function write(value) {
        value.v = 1;
        try { window.localStorage.setItem(KEY, JSON.stringify(value)); } catch (e) { /* storage blocked: ask every time */ }
    }
    return {
        embedAllowed: function (provider) {
            var embeds = read().embeds;
            return !!(provider && embeds && embeds[provider] === true);
        },
        setEmbedAllowed: function (provider, allowed) {
            var value = read();
            if (!value.embeds || typeof value.embeds !== 'object') value.embeds = {};
            if (allowed) value.embeds[provider] = true; else delete value.embeds[provider];
            write(value);
        }
    };
})();

// Media popup (YDICT-114). Sidebar thumbnails open #media-modal. Platform embeds load only after the visitor
// clicks Play in the consent notice (or has chosen "Always allow" for that platform); closing the popup empties
// it, which stops playback.
(function () {
    var opener = null;
    var current = null;

    function format(template, value) { return (template || '').replace('{0}', value || ''); }
    function modal() { return document.getElementById('media-modal'); }
    function part(selector) { return modal().querySelector(selector); }

    function buildEmbed(media) {
        var frame = document.createElement('iframe');
        frame.src = media.src;
        frame.title = media.caption || media.kindName || '';
        frame.setAttribute('data-shape', media.shape || 'landscape');
        frame.setAttribute('referrerpolicy', 'strict-origin-when-cross-origin');
        frame.setAttribute('allowfullscreen', '');
        // Sandboxed for every provider. allow-popups-to-escape-sandbox is needed: without it a link opened from
        // inside the embed (Watch on YouTube, View profile) inherits the sandbox and YouTube, Instagram, Facebook
        // and X refused to load it (YDICT-77). Playback worked without it.
        frame.setAttribute('sandbox', 'allow-scripts allow-same-origin allow-popups allow-popups-to-escape-sandbox allow-presentation');
        frame.setAttribute('allow', 'accelerometer; autoplay; clipboard-write; encrypted-media; gyroscope; picture-in-picture; web-share');
        return frame;
    }

    function buildNative(media) {
        var element;
        if (media.kind === 'image') {
            element = document.createElement('img');
            element.alt = media.caption || '';
            element.setAttribute('referrerpolicy', 'no-referrer');
        } else {
            element = document.createElement(media.kind === 'audio' ? 'audio' : 'video');
            element.controls = true;
            element.autoplay = true;
            element.preload = 'auto';
        }
        element.src = media.src;
        return element;
    }

    // Native media takes focus so its controls work from the keyboard. An embed doesn't: focus inside a
    // third-party frame sends key presses to that site, so Escape would no longer close the popup.
    function showInStage(element, focusIt) {
        var stage = part('.media-stage');
        stage.textContent = '';
        stage.appendChild(element);
        if (focusIt) {
            element.tabIndex = -1;
            element.focus();
        }
    }

    function showForget(media) {
        var forget = part('.media-consent-forget');
        forget.hidden = !(media.provider && window.ywConsent.embedAllowed(media.provider));
        forget.textContent = format(modal().getAttribute('data-stop-allowing'), media.platform);
    }

    function loadEmbed(media) {
        part('.media-consent').hidden = true;
        showInStage(buildEmbed(media), false);
        showForget(media);
        part('button.close').focus();
    }

    function showConsent(media) {
        var m = modal();
        part('.media-consent-text').textContent = format(m.getAttribute('data-cookie-notice'), media.platform);
        part('.media-consent-play').textContent = m.getAttribute(media.video ? 'data-play' : 'data-view-post');
        part('.media-consent-always').checked = false;
        part('.media-consent-always-text').textContent = format(m.getAttribute('data-always-allow'), media.platform);
        part('.media-consent').hidden = false;
    }

    function open(thumb) {
        var m = modal();
        if (!m || !window.jQuery) return;
        var d = thumb.dataset;
        current = {
            kind: d.kind, src: d.src, openUrl: d.openUrl, platform: d.platform, provider: d.provider,
            shape: d.shape, video: d.video === 'true', caption: d.caption, kindName: d.kindName
        };
        opener = thumb;

        part('.modal-title').textContent = current.caption || current.kindName || '';
        part('.modal-dialog').classList.toggle('media-modal-portrait', current.kind === 'iframe' && current.shape === 'portrait');
        part('.media-stage').textContent = '';
        part('.media-consent').hidden = true;
        part('.media-consent-forget').hidden = true;

        var openLink = part('.media-modal-open');
        openLink.hidden = !current.platform;
        openLink.href = current.openUrl || '#';
        openLink.textContent = format(m.getAttribute('data-open-on'), current.platform);

        current.needsConsent = current.kind === 'iframe' && !window.ywConsent.embedAllowed(current.provider);
        if (current.needsConsent) showConsent(current);
        window.jQuery(m).modal('show');
    }

    document.addEventListener('click', function (event) {
        var target = event.target;
        if (!target.closest) return;

        var thumb = target.closest('button.media-thumb');
        if (thumb) { open(thumb); return; }
        if (!current) return;

        if (target.closest('.media-consent-play')) {
            if (part('.media-consent-always').checked) window.ywConsent.setEmbedAllowed(current.provider, true);
            loadEmbed(current);
        } else if (target.closest('.media-consent-forget')) {
            window.ywConsent.setEmbedAllowed(current.provider, false);
            part('.media-consent-forget').hidden = true;
        }
    });

    // Bootstrap closes on Escape only once focus is inside the popup, which happens after its fade-in;
    // this also catches an Escape pressed during that moment.
    document.addEventListener('keydown', function (event) {
        if (current && (event.key === 'Escape' || event.key === 'Esc') && window.jQuery) window.jQuery(modal()).modal('hide');
    });

    document.addEventListener('DOMContentLoaded', function () {
        var m = modal();
        if (!m || !window.jQuery) return;
        window.jQuery(m)
            .on('shown.bs.modal', function () {
                if (!current) return;
                if (current.needsConsent) part('.media-consent-play').focus();
                else if (current.kind === 'iframe') loadEmbed(current);
                else showInStage(buildNative(current), true);
            })
            .on('hidden.bs.modal', function () {
                // Removing the player stops playback.
                part('.media-stage').textContent = '';
                part('.media-consent').hidden = true;
                current = null;
                if (opener) opener.focus();
                opener = null;
            });
    });
})();
