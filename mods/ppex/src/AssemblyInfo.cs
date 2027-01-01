using ExpandedLib.Registries;

// The bare block-entity keys ({ShortId}, {shortid}) are the class names published worlds saved; a
// bare key another mod also claims stays this assembly's, whichever registers first.
[assembly: ExPublishedSaveKeys]

// The domain every registrable type in this assembly is keyed under.
[assembly: ExDomain("ppex")]
