// Run only on a scratch copy of the repository's synthetic example.
(function () {
    "use strict";
    var file=scriptArgs[0], root=scriptArgs[1]+"/";
    function save(input, output, edit, options) {
        var doc=Document.openDocument(input);
        edit(doc);
        doc.save(root+output+".pdf",options);
    }
    save(file,"highlight",function(doc) {
        var page=doc.loadPage(0);
        var mark=page.createAnnotation("Highlight");
        mark.setQuadPoints([[42,77,230,77,42,91,230,91]]);
        mark.setColor([1,0.9,0]);
        mark.update();
        page.update();
    },"incremental,compress");
    save(root+"highlight.pdf","comment",function(doc) {
        var page=doc.loadPage(0);
        var note=page.createAnnotation("Text");
        note.setRect([40,40,64,64]);
        note.setContents("A note for the local test");
        note.update();
        page.update();
    },"incremental,compress");
    save(root+"comment.pdf","markup",function(doc) {
        var page=doc.loadPage(0);
        var underline=page.createAnnotation("Underline");
        underline.setQuadPoints([[42,115,230,115,42,129,230,129]]);
        underline.update();
        var ink=page.createAnnotation("Ink");
        ink.setInkList([[[40,175],[44,183],[57,168]]]);
        ink.update();
        var text=page.createAnnotation("FreeText");
        text.setRect([112,160,220,192]);
        text.setDefaultAppearance("Helv",12,[0,0,0]);
        text.setContents("Read again");
        text.update();
        page.update();
    },"incremental,compress");
    save(root+"markup.pdf","rewrite",function(doc) {
        var page=doc.loadPage(0);
        var notes=page.getAnnotations();
        for(var i=0;i<notes.length;i++) page.deleteAnnotation(notes[i]);
        page.update();
    },"garbage,compress,compress-images,compress-fonts");
    save(root+"comment.pdf","replacement",function(doc) {
        doc.findPage(0).put("Contents",doc.addStream("0 0 0 rg 20 50 80 140 re f"));
    },"incremental,compress");
    save(file,"shorter",function(doc) {
        doc.deletePage(0);
    },"garbage");
})();
