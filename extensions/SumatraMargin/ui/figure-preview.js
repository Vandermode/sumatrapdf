// Run by the installed SumatraPDF MuPDF tool. Coordinates throughout are
// page points, origin at the top left. Only the selected link is resolved.
// Keep this file compatible with MuJS (ES5).
(function () {
    "use strict";
    var min = Math.min, max = Math.max, abs = Math.abs;
    function width(r) { return r[2] - r[0]; }
    function height(r) { return r[3] - r[1]; }
    function cx(r) { return (r[0] + r[2]) / 2; }
    function cy(r) { return (r[1] + r[3]) / 2; }
    function overlap(a, b) { return min(a[2], b[2]) - max(a[0], b[0]); }
    function gap(a, b) { return max(0, a[1] - b[3], b[1] - a[3]); }
    function area(r) { return max(0, width(r)) * max(0, height(r)); }
    function union(a, b) {
        return a ? [min(a[0], b[0]), min(a[1], b[1]), max(a[2], b[2]), max(a[3], b[3])] : b.slice();
    }
    function clip(a, b) { return [max(a[0], b[0]), max(a[1], b[1]), min(a[2], b[2]), min(a[3], b[3])]; }
    function contains(a, x, y) { return x >= a[0] && x <= a[2] && y >= a[1] && y <= a[3]; }
    function valid(r) { return r && isFinite(area(r)) && area(r) > 0; }
    function clean(s) {
        return s.replace(/\uFB01/g, "fi").replace(/\uFB00/g, "ff").replace(/\u00AD/g, "")
            .replace(/[\u2010-\u2015\u2212]/g, "-").replace(/[\u00a0\u2000-\u200b\u202f]/g, " ")
            .replace(/\s+/g, " ").replace(/^\s+|\s+$/g, "");
    }
    var figureWord = "(?:fig(?:ure)?s?\\.?|abb(?:ildung)?\\.?|figura|图|圖)";
    var number = "([A-Z]?\\d{1,5}(?:[.\\-]\\d{1,4}){0,4})";
    var captionPattern = new RegExp("^" + figureWord + "\\s*" + number + "(?![\\d]|[.\\-]\\d)", "i");
    var explicitRef = new RegExp(figureWord + "\\s*(?:[A-Z]?\\d[.\\d-]*[a-z]?\\s*(?:[,;&-]|and|to|or)\\s*)*$", "i");
    var numberPattern = new RegExp(number, "i");
    function id(text) { return text.toUpperCase().replace(/-/g, "."); }

    function sourceAt(doc, page, x, y) {
        var hit = null, r = null;
        page.getLinks().forEach(function (link) {
            var b = link.getBounds();
            if (!link.isExternal() && contains(b, x, y) && (!r || area(b) < area(r))) {
                r = b;
                hit = link;
            }
        });
        if (!hit || width(r) > 260 || height(r) > 70) return null;
        var dest = doc.resolveLinkDestination(hit);
        if (!dest || !(dest.page >= 0 && dest.page < doc.countPages())) return null;
        // A PDF often makes only the number clickable. Read glyphs on its
        // baseline, including the word immediately before the annotation.
        var glyphs = [], collecting = false;
        page.toStructuredText().walk({
            beginLine: function (box) {
                collecting = abs(cy(box) - cy(r)) < max(4, height(r) * 0.7) && overlap(box, r) >= -120;
            },
            onChar: function (c, pt, font, size, q) {
                if (!collecting || glyphs.length > 1000) return;
                var px = (q[0] + q[2] + q[4] + q[6]) / 4;
                if (px >= r[0] - 120 && px <= r[2] + 1) glyphs.push({x:px, c:c});
            }
        });
        glyphs.sort(function (a, b) { return a.x - b.x; });
        var before = "", text = "";
        glyphs.forEach(function (g) {
            if (g.x < r[0] - 0.25) before += g.c;
            else text += g.c;
        });
        text = clean(text);
        var m = numberPattern.exec(text);
        if (!m) return null;
        var prefix = clean(before + text.slice(0, m.index));
        var explicit = explicitRef.test(prefix);
        // Never turn an equation, a reference entry, or an ordinary page
        // number into a preview of an unrelated figure with the same number.
        if (!explicit && (!/^(?:\s*|.*\b(?:fig|figure)\s*\.?\s*)$/i.test(prefix) ||
                          !/^[A-Za-z]?\d+[.-]\d+[a-z]?$/i.test(text))) return null;
        return {source:r, to:dest.page + 1, x:dest.x, y:dest.y, number:m[1], explicit:explicit};
    }

    function layout(page) {
        var bounds = page.getBounds(), lines = [], marks = [], row, block = 0;
        function mark(r, kind) {
            if (marks.length > 40000) throw new Error("Drawing limit");
            r = clip(r, bounds);
            if (!valid(r) || area(r) > area(bounds) * 0.91) return;
            if (height(r) < 2 && width(r) > width(bounds) * 0.65) return;
            marks.push({r:r, kind:kind});
        }
        page.toStructuredText("preserve-images,vectors,lazy-vectors").walk({
            beginTextBlock: function () { ++block; },
            beginLine: function (r, vertical, dir) {
                if (lines.length > 5000) throw new Error("Line limit");
                row = {r:r, block:block, text:"", horizontal:!vertical && abs(dir[1]) < 0.15};
            },
            onChar: function (c) { if (row.text.length < 1200) row.text += c; },
            endLine: function () {
                row.text = clean(row.text);
                if (row.text && valid(row.r)) lines.push(row);
            },
            onImageBlock: function (r) { mark(r, "image"); },
            onVector: function (r, flags, color) {
                if (color[0] > 0.993 && color[1] > 0.993 && color[2] > 0.993) return;
                mark(r, flags.isStroked ? "stroke" : "fill");
            }
        });
        lines.sort(function (a, b) { return cy(a.r) - cy(b.r) || a.r[0] - b.r[0]; });
        var caps = [];
        lines.forEach(function (line, index) {
            if (!line.horizontal || !/^(?:fig|abb|图|圖)/i.test(line.text)) return;
            var label = line.text, box = line.r;
            // Bold prefixes and caption bodies may have separate text spans.
            for (var k = max(0, index - 6); k < min(index + 7, lines.length); ++k) {
                var other = lines[k];
                if (other === line || abs(cy(other.r) - cy(box)) > height(box) * 0.47) continue;
                if (other.r[0] < box[2] - 1 || other.r[0] > box[2] + 1.5 * height(box)) continue;
                if (captionPattern.test(other.text)) continue;
                box = union(box, other.r);
                label += " " + other.text;
            }
            var m = captionPattern.exec(label);
            if (!m) return;
            var cap = {r:box, number:m[1], block:line.block, text:label, line:line};
            line.caption = true;
            caps.push(cap);
        });
        return {bounds:bounds, marks:marks, lines:lines, caps:caps};
    }

    function captionAt(data, hit) {
        var best = null, cost = Infinity;
        data.caps.forEach(function (cap) {
            if (id(cap.number) !== id(hit.number)) return;
            var dy = hit.y == null ? 0 : cap.r[1] - hit.y;
            var d = hit.x == null ? 0 : max(0, cap.r[0] - hit.x, hit.x - cap.r[2]) * 0.45;
            d += dy < -28 ? 500 + abs(dy) : abs(dy) * 0.32;
            if (cap.text.match(/^\S+\s+\d[\d.-]*\s+(?:shows?|illustrates?|depicts?|gives?|is|has|can)\b/i)) d += 120;
            if (d < cost) { cost = d; best = cap; }
        });
        return best;
    }

    // Restrict the search to one column only where there is evidence of a
    // second column. A short, left-aligned caption can belong to a wide plot.
    function laneFor(data, cap) {
        var b = data.bounds, mid = cx(b), w = width(b), left = cx(cap.r) < mid;
        var lane = b.slice(), paired = false, prose = 0, across = false;
        if (cap.r[0] < mid - 0.06*w && cap.r[2] > mid + 0.06*w) return lane;
        data.caps.forEach(function (o) {
            if (o === cap || (cx(o.r) < mid) === left || overlap(o.r, cap.r) >= 0) return;
            // Unequal-height figures in adjacent columns can have captions
            // far apart. Verify that the neighboring artwork reaches the
            // vertical band of this figure before treating them separately.
            if (abs(cy(o.r) - cy(cap.r)) < 55) paired = true;
            else if (abs(cy(o.r) - cy(cap.r)) < 300 && data.marks.some(function (mark) {
                var r = mark.r;
                return height(r) > 22 && width(r) > w * 0.10 && overlap(r, o.r) > 0 &&
                    (left ? r[0] >= mid - 3 : r[2] <= mid + 3) && r[1] < cap.r[1] &&
                    abs(r[3] - o.r[1]) < 52 && r[3] > cap.r[1] - 235;
            })) paired = true;
        });
        data.lines.forEach(function (l) {
            if (l.r[1] < cap.r[1] - 285 || l.r[1] > cap.r[3] + 14 || l.text.length < 18) return;
            if (left ? l.r[0] > mid : l.r[2] < mid) ++prose;
        });
        data.marks.forEach(function (o) {
            var r = o.r;
            if (height(r) < 17 || r[3] < cap.r[1] - 90 || r[3] > cap.r[1] + 8) return;
            if (r[0] < mid - w * 0.09 && r[2] > mid + w * 0.09) across = true;
        });
        if (paired || (!across && prose >= 2)) {
            if (left) lane[2] = mid; else lane[0] = mid;
        }
        return lane;
    }

    function captionBox(data, cap, lane) {
        var box = cap.r.slice(), leading = height(cap.r);
        data.lines.forEach(function (l) {
            var r = l.r;
            if (l.caption || !l.horizontal || cy(r) <= cy(cap.r) + leading * 0.48) return;
            if (r[1] - box[3] > leading * 0.45 || r[3] - cap.r[1] > leading * 15) return;
            if (height(r) < leading * 0.68 || height(r) > leading * 1.18) return;
            if (overlap(r, lane) < width(r) * 0.9 || overlap(r, box) <= 0) return;
            if (l.block !== cap.block && (abs(r[0] - cap.r[0]) > leading * 1.6 || r[1] - box[3] > 1)) return;
            box = union(box, r);
        });
        return box;
    }

    // A caption may sit beside a diagram or precede it. Only use a clear
    // neighboring image or filled panel, never the next numbered drawing.
    function alternate(data, hit, cap, lane, caption, withCaption, beside) {
        var best = null, score = Infinity;
        data.marks.forEach(function (m) {
            var r = m.r;
            if (m.kind === "stroke" || height(r) < 22 || width(r) < 40) return;
            var d = abs(r[1] - caption[3]);
            if (beside) {
                if (overlap(r, caption) > 0 || cy(cap.r) < r[1] - 2 || cy(cap.r) > r[3] + 2) return;
                if (hit.y == null || abs(hit.y - r[1]) > 35 || (hit.x != null && abs(hit.x - r[0]) > 64)) return;
                d = abs(hit.y - r[1]);
            } else {
                if (overlap(r, caption) < 6 || r[1] < caption[3] - 1 || d > 32) return;
                if (hit.y != null && abs(hit.y - cap.r[1]) > 38) return;
            }
            if (data.caps.some(function (o) {
                return o !== cap && overlap(o.r, r) > 4 && o.r[1] >= r[3] - 3 && o.r[1] < r[3] + 44;
            })) return;
            if (d < score) { score = d; best = r; }
        });
        if (!best) return null;
        var box = best.slice(), pad = 3;
        if (withCaption) box = union(box, caption);
        box[0] -= pad; box[1] -= pad; box[2] += pad; box[3] += pad;
        if (!beside && !withCaption) box[1] = max(box[1], caption[3]);
        return clip(box, data.bounds);
    }

    function figureRegion(data, hit, cap, withCaption) {
        var lane = laneFor(data, cap), scan = lane.slice(), leading = height(cap.r);
        var capRect = captionBox(data, cap, lane);
        var side = alternate(data, hit, cap, lane, capRect, withCaption, true);
        if (side) return side;
        var anchor = hit.y, before = anchor != null && anchor < cap.r[1] - max(26, leading * 2);
        scan[3] = cap.r[1];
        // Another numbered caption in this same column is a hard boundary.
        data.caps.forEach(function (other) {
            if (other === cap || overlap(other.r, lane) < width(other.r) * 0.55 || other.r[3] > scan[3]) return;
            if (other.r[3] > scan[1]) scan[1] = captionBox(data, other, lane)[3];
        });
        var shapes = [], pad = min(8, max(3, leading / 3));
        data.marks.forEach(function (m) {
            var r = m.r;
            // Stroke joins may give a vector an inflated bounding box. Keep
            // strokes at the edge but reject page frames and background art.
            if (!contains(scan, cx(r), cy(r)) || overlap(r, lane) < width(r) * 0.62) return;
            if (height(r) > height(scan) + (m.kind === "stroke" ? 64 : 4)) return;
            if (before && r[3] < anchor - 8) return;
            if (m.kind !== "stroke" && (r[3] > scan[3] + 3 || r[1] < scan[1] - 3)) return;
            if (height(r) < 2.5 && width(r) > width(lane) * 0.65) return;
            if (width(r) + height(r) < 3) return;
            shapes.push({r:clip(r, scan), kind:m.kind});
        });
        if (!shapes.length) return alternate(data, hit, cap, lane, capRect, withCaption, false);
        // Grow upwards from the closest substantive drawing. A full line of
        // prose in a gap stops growth even if the anchor is high on the page.
        shapes.sort(function (a, b) { return b.r[3] - a.r[3]; });
        var box = null, solid = null, joined = 0;
        for (var j = 0; j < shapes.length; ++j) {
            var shape = shapes[j], r = shape.r;
            if (box && r[3] < box[1] - max(22, leading * 1.75)) {
                if (!before || r[3] < anchor || box[1] <= anchor + 8 || box[1] - r[3] > 56) break;
            }
            if (box && r[3] < box[1] - 7) {
                var intervening = data.lines.some(function (l) {
                    return l.r[1] >= r[3] - 1 && cy(l.r) < box[1] - 2 && l.text.length > 42 &&
                        overlap(l.r, lane) > width(lane) * 0.36;
                });
                if (intervening) break;
            }
            if (shape.kind !== "stroke" && width(r) > 20 && height(r) > 14) solid = union(solid, r);
            if (width(r) > 2 || height(r) > 2) ++joined;
            box = union(box, r);
        }
        if (!box || width(box) < 22 || height(box) < 15 || area(box) < 920)
            return alternate(data, hit, cap, lane, capRect, withCaption, false);
        if (!solid && joined < 2 && width(box) + height(box) < 100) return null;
        if (scan[3] - box[3] > max(44, leading * 3.2) && !before) return null;
        if (!hit.explicit && (anchor == null || min(abs(anchor - box[1]), abs(anchor - cap.r[1])) > 22)) return null;

        // Filled panels and bitmaps give tighter boundaries than miter joins.
        // Keep nearby labels, axis titles, and subfigure letters with the art.
        if (solid && width(solid) > width(box) * 0.75 && height(solid) > height(box) * 0.77) box = solid.slice();
        if (before && box[1] < anchor - 4 && box[3] > anchor + 8 && (!solid || solid[1] >= anchor - 3))
            box[1] = max(scan[1], anchor - 4);
        var base = box.slice();
        data.lines.forEach(function (l) {
            var r = l.r;
            if (!contains(scan, cx(r), cy(r)) || l.caption || r[3] > scan[3] + 1) return;
            if (overlap(r, lane) < width(r) * 0.85 || overlap(r, base) < -min(26, 1.8*leading)) return;
            var dy = gap(r, base);
            if (dy > min(16, leading * 1.25) || r[1] < scan[1] - 2) return;
            var outside = cy(r) < base[1] || cy(r) > base[3];
            var prose = l.text.length > 46 || (l.text.length > 24 && /[.!?。]$/.test(l.text));
            if (outside && (prose || height(r) > leading * 1.45 || (before && r[3] < anchor - 2))) return;
            if (outside && r[3] <= base[1] && dy > 5 && height(r) >= leading && l.text.length > 10) return;
            if (r[0] < base[0] - 40 && r[2] > base[2] + 40 && prose) return;
            box = union(box, r);
        });
        // Do not include fragments of the paragraph immediately above a plot.
        data.lines.forEach(function (l) {
            var r = l.r;
            if (!l.horizontal || overlap(r, box) <= 0 || r[1] >= cy(base)) return;
            if (r[3] <= box[1] + 0.5) scan[1] = max(scan[1], r[3]);
            else if (r[3] < base[1] + 19 && l.text.length > 45 && (!solid || r[3] <= solid[1]))
                box[1] = max(box[1], r[3]);
        });
        if (withCaption) {
            box = union(box, capRect);
            scan[3] = min(lane[3], capRect[3] + 1);
        }
        box = clip([box[0] - pad, box[1] - pad, box[2] + pad, box[3] + pad], scan);
        if (!valid(box) || height(box) < 14 || width(box) < 22 || height(box) > 2600 || width(box) > 2600) return null;
        return box;
    }

    function preview() {
        var source = Number(scriptArgs[1]), x = Number(scriptArgs[2]), y = Number(scriptArgs[3]);
        var maxW = min(2048, Number(scriptArgs[4])), maxH = min(1800, Number(scriptArgs[5]));
        if (!(source >= 1 && maxW >= 100 && maxH >= 100)) return null;
        var doc = Document.openDocument(scriptArgs[0]);
        if (doc.needsPassword() || source > doc.countPages()) return null;
        var hit = sourceAt(doc, doc.loadPage(source - 1), x, y);
        if (!hit) return null;
        var target = doc.loadPage(hit.to - 1), data = layout(target);
        var cap = captionAt(data, hit);
        if (!cap) return null;
        var box = figureRegion(data, hit, cap, scriptArgs[6] === "caption");
        if (!box) return null;
        var scale = min(maxW / width(box), maxH / height(box), 5);
        var w = Math.ceil(width(box) * scale), h = Math.ceil(height(box) * scale);
        var pix = new Pixmap(ColorSpace.DeviceRGB, [0, 0, w, h], false);
        pix.clear(255);
        var device = new DrawDevice(Matrix.identity, pix);
        try { target.runPageContents(device, [scale, 0, 0, scale, -box[0]*scale, -box[1]*scale]); }
        finally { device.close(); }
        return {meta:{number:cap.number, to:hit.to, source:hit.source, crop:box}, pix:pix};
    }

    var result = preview();
    if (result) {
        print(JSON.stringify(result.meta));
        result.pix.saveAsPNG("/dev/stdout");
    } else print("null");
}());
