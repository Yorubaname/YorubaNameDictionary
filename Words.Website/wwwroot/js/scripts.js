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
        var names = new Bloodhound({
            datumTokenizer: Bloodhound.tokenizers.whitespace,
            queryTokenizer: Bloodhound.tokenizers.whitespace,
            remote: {
                url: '/api/v1/words/search/autocomplete?q=%QUERY',
                wildcard: '%QUERY',
                transform: function (suggestions) {
                    return suggestions.slice(0, maxSuggestions);
                }
            }
        });

        var searchInputs = $('#search-tph .th');
        searchInputs.typeahead({
                hint: true,
                highlight: true,
                minLength: 1
            },
            {
                name: 'searchname',
                source: names,
                // Typeahead 0.11.1 drops async results when the dataset limit equals the result count.
                limit: maxSuggestions * 2
            }
        );
        searchInputs.on('typeahead:select', function (event, entry) {
            window.location.href = '/entries/' + encodeURIComponent(entry);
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

// Click-to-load media embeds (YDICT-77): no third-party request happens before the click.
document.addEventListener('click', function (event) {
    var button = event.target.closest && event.target.closest('button.media-load');
    if (!button) return;
    var placeholder = button.closest('.media-placeholder');
    if (!placeholder) return;

    var item = placeholder.closest('.media-item');
    var caption = item && item.querySelector('small.fst-italic');
    var openLink = item && item.querySelector('a.media-open');
    var frame = document.createElement('iframe');
    frame.className = 'media-frame';
    frame.src = placeholder.getAttribute('data-embed-src');
    frame.title = (caption && caption.textContent) || (openLink && openLink.textContent) || '';
    frame.setAttribute('data-shape', placeholder.getAttribute('data-shape') || 'landscape');
    frame.setAttribute('loading', 'lazy');
    frame.setAttribute('referrerpolicy', 'strict-origin-when-cross-origin');
    frame.setAttribute('allowfullscreen', '');
    // Sandboxed for every provider. allow-popups-to-escape-sandbox is needed: without it a link opened from
    // inside the embed (Watch on YouTube, View profile) inherits the sandbox and YouTube, Instagram, Facebook
    // and X refused to load in a check of the popup (YDICT-77 Task 8 fix round 1). Playback worked without it.
    frame.setAttribute('sandbox', 'allow-scripts allow-same-origin allow-popups allow-popups-to-escape-sandbox allow-presentation');
    frame.setAttribute('allow', 'accelerometer; autoplay; clipboard-write; encrypted-media; gyroscope; picture-in-picture; web-share');
    placeholder.replaceWith(frame);
    frame.tabIndex = -1;
    frame.focus();
});
