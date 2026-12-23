// Run locally by sumatrapdf-tool, never by the chat WebView.
// Grafting copies page contents, resources (including images), boxes and
// rotation. It omits /Annots, the trailer ID and document-level metadata.
// Stream fixed-size groups directly to the caller's digest, not to a file.
(function () {
    "use strict";
    // A legacy link may identify the intact file before an incremental save.
    var doc = scriptArgs.length > 1
        ? new PDFDocument(readFile(scriptArgs[0]).slice(0, Number(scriptArgs[1])))
        : Document.openDocument(scriptArgs[0]);
    var pages = doc.countPages();
    if (doc.needsPassword() || !pages) throw new Error("No accessible PDF pages");
    function writeGroup(start, end) {
        var part = new PDFDocument();
        var map = part.newGraftMap();
        for (var i = start; i < end; ++i) map.graftPage(-1, doc, i);
        // Normalize compressed page streams without inflating all scan images.
        part.save("/dev/stdout", "regenerate-id=no,reproducible=yes,decompress,compress-images,compress-fonts");
    }
    // The group size is part of the versioned identity format.
    for (var first = 0; first < pages; first += 32) {
        writeGroup(first, Math.min(first + 32, pages));
        gc();
    }
})();
