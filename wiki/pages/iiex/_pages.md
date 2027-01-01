---
kinds:
  machines:
    - group: "Furnaces"
      pages:
        - slug: coldblastfurnace
          title: "Cold blast furnace"
          blocks: ["iiex:furnace-coldblasthearth-*", "iiex:furnace-coldblasttop-*", "iiex:furnace-chargepile"]
        - slug: cupola
          title: "Cupola"
          blocks: ["iiex:furnace-cupolahearth-*", "iiex:furnace-cupolatop-*", "iiex:cupolahat-cone", "iiex:cupolahat"]
        - slug: puddlingfurnace
          title: "Puddling furnace"
          blocks: ["iiex:furnace-puddlinghearth-*", "iiex:furnace-puddlingfirebox-*", "iiex:furnace-puddlingroof-*", "iiex:furnace-puddlingtop-*", "iiex:furnace-puddlingpull-*", "iiex:furnace-stackfoot*", "iiex:cast-puddlinghearth-sides", "iiex:cast-puddlingchimneytop"]
        - slug: hollowfire
          blocks: ["iiex:furnace-hollowfire-*", "iiex:cast-hollowfire-cock", "iiex:cast-hollowfire-doorpost", "iiex:cast-hollowfire-frame", "iiex:cast-hollowfire-front", "iiex:cast-hollowfire-hearthplates", "iiex:cast-hollowfire-nozzle", "iiex:cast-hollowfire-reducer", "iiex:cast-hollowfire-roofplate", "iiex:cast-hollowfire-tueiron", "iiex:cast-hollowfire-upright"]
        - slug: smokestack
          title: "Smoke stack"
          blocks: ["iiex:smokestack-intake-*", "iiex:flue-straight-*", "iiex:flue-junction-*"]
    - group: "Air and power"
      pages:
        - slug: twintubblower
          blocks: ["iiex:furnace-twintubblower-*"]
        - slug: breastwheel
          blocks: ["iiex:mpenergy-breastwheel-normal-*", "iiex:cast-breastwheel-beam", "iiex:cast-breastwheel-shroud", "iiex:cast-breastwheel-centre"]
        - slug: flywheel
          blocks: ["iiex:mpenergy-flywheel-normal-*", "iiex:cast-flywheel-standardsole", "iiex:cast-flywheel-spoke"]
        - slug: takeoff
          blocks: ["iiex:mpenergy-takeoff-*", "iiex:cog-*"]
    - group: "Forge and mill"
      pages:
        - slug: bellyhelve
          blocks: ["iiex:forming-bellyhelve-*", "iiex:cast-bellyhelve-stock", "iiex:helveface", "iiex:helvepad", "iiex:helvelifter", "iiex:helveprop"]
        - slug: rollingmill
          blocks: ["iiex:forming-rollingmill-*", "iiex:cast-rollingmill-bed", "iiex:cast-rollingmill-apron", "iiex:rollingmill-screwkey"]
        - slug: shear
          blocks: ["iiex:forming-shear-*", "iiex:cast-shear-soleplates", "iiex:cast-shear-bladestandard", "iiex:cast-shear-sideframes", "iiex:cast-shear-lever"]
    - group: "Fasteners"
      pages:
        - slug: nailcutter
          blocks: ["iiex:forming-nailcutter-*", "iiex:cast-nailmachine-basedeck", "iiex:cast-nailmachine-basewalls", "iiex:cast-nailmachine-cutter", "iiex:cast-nailmachine-headingram", "iiex:cast-nailmachine-ramlever", "iiex:cast-nailmachine-wheel"]
        - slug: riveter
          blocks: ["iiex:forming-riveter-*", "iiex:cast-rivetmachine-bed", "iiex:cast-rivetmachine-framen", "iiex:cast-rivetmachine-frames", "iiex:cast-rivetmachine-headgear", "iiex:cast-rivetmachine-rivetblock"]
        - slug: boltcutter
          blocks: ["iiex:forming-boltcutter-*", "iiex:cast-boltcutter-bed", "iiex:cast-boltcutter-legs", "iiex:cast-boltcutter-head", "iiex:cast-boltcutter-diecarriage", "iiex:cast-boltcutter-tapcarriage"]
    - group: "Machine tools"
      pages:
        - slug: lathe
          blocks: ["iiex:forming-lathe-*", "iiex:castsoleplate-half", "iiex:crankhandle"]
        - slug: drillingpress
          blocks: ["iiex:forming-drillingpress-*", "iiex:cast-drillpress-tie"]
        - slug: shaper
          blocks: ["iiex:forming-shaper-*", "iiex:cast-shaper-frame", "iiex:cast-shaper-standard", "iiex:cast-shaper-rocker", "iiex:cast-shaper-table"]
  stations:
    - group: "Benches and anvil"
      pages:
        - slug: designtable
          blocks: ["iiex:crafting-designtable-*", "iiex:crafting-officetable-*"]
        - slug: workbench
          blocks: ["iiex:crafting-workbench-*", "iiex:legvice", "iiex:viceleg-fixed", "iiex:viceleg-hinged", "iiex:vicejaw", "iiex:vicescrewblank", "iiex:vicescrew", "iiex:vicespring"]
        - slug: ledger
          blocks: ["iiex:crafting-ledger-*", "iiex:orderbook"]
        - slug: castanvil
          title: "Cast iron anvil"
          blocks: ["iiex:castanvil-@(bare|iron|meteoriciron|steel)", "iiex:castanvil-rough", "iiex:anvilface-*", "iiex:anvilkey"]
    - group: "Ore and charging"
      pages:
        - slug: beddingfloor
          title: "Bedding floor"
          blocks: ["iiex:@(ore-beddingfloor-birch|ore-beddingfloor-oak|ore-beddingfloor-maple|ore-beddingfloor-pine|ore-beddingfloor-acacia|ore-beddingfloor-kapok|ore-beddingfloor-baldcypress|ore-beddingfloor-larch|ore-beddingfloor-redwood|ore-beddingfloor-ebony|ore-beddingfloor-walnut|ore-beddingfloor-purpleheart)-.*", "iiex:@(ore-beddingfloor-black|ore-beddingfloor-brown|ore-beddingfloor-cream|ore-beddingfloor-gray|ore-beddingfloor-orange|ore-beddingfloor-red|ore-beddingfloor-tan)-.*"]
        - slug: chargingbox
          blocks: ["iiex:chargingbox", "iiex:chargingbox-placed-*"]
    - group: "Casting floor"
      pages:
        - slug: sandbed
          blocks: ["iiex:casting-sandbed-*"]
        - slug: smallflask
          blocks: ["iiex:casting-smallflask-*"]
        - slug: floorflask
          title: "Floor flask and pit flask"
          blocks: ["iiex:casting-floorflask-*"]
        - slug: longflask
          blocks: ["iiex:casting-longflask-*", "iiex:cast-longflask-dragside", "iiex:cast-longflask-dragendnorth", "iiex:cast-longflask-dragendsouth", "iiex:cast-longflask-dragcornerl", "iiex:cast-longflask-dragcornerr", "iiex:cast-longflask-dragbar", "iiex:cast-longflask-copeendnorth", "iiex:cast-longflask-copeendsouth", "iiex:cast-longflask-copewest", "iiex:cast-longflask-copesideeast", "iiex:cast-longflask-copesidemiddle", "iiex:cast-longflask-copebar", "iiex:cast-longflask-copeanchor", "iiex:cast-longflask-copehinge"]
        - slug: shankladle
          title: "Shank ladle"
          blocks: ["iiex:molten-shankladle-*", "iiex:shankladle-bowl", "iiex:cast-shankladle"]
        - slug: ladle
          blocks: ["iiex:molten-ladle-*", "iiex:cast-ladle-standard"]
        - slug: ladlesupport
          blocks: ["iiex:molten-ladlesupport-*", "iiex:cast-ladlesupport-standard", "iiex:cast-ladlesupport-launder"]
  parts:
    - group: "Diagrams, patterns and cores"
      pages:
        - slug: diagram
          tackle: true
          blocks: ["iiex:diagram-*"]
        - slug: pattern
          tackle: true
          blocks: ["iiex:pattern-*"]
        - slug: core
          title: "Core boxes and cores"
          states:
            corebox: ["iiex:corebox-*"]
            greensandcore: ["iiex:greensandcore-*"]
            drysandcore: ["iiex:drysandcore-*"]
    - group: "Hand tools"
      pages:
        - slug: file
          states:
            filebit: ["iiex:filebit-*"]
            file: ["iiex:file-*"]
        - slug: handdrill
          states:
            bracebit: ["iiex:bracebit-*"]
            bracefeedscrew: ["iiex:bracefeedscrew"]
            bracelever: ["iiex:bracelever"]
            bracespindle: ["iiex:bracespindle"]
            handdrill: ["iiex:handdrill-*"]
        - slug: scraper
          states:
            scraperbit: ["iiex:scraperbit-*"]
            scraper: ["iiex:scraper-*"]
        - slug: calipers
          blocks: ["iiex:calipers-*"]
        - slug: screwplate
          blocks: ["iiex:screwplate-*"]
        - slug: trowel
          states:
            trowelblade: ["iiex:trowelblade"]
            trowel: ["iiex:trowel-*"]
        - slug: tool-paddle
          blocks: ["iiex:tool-paddle"]
        - slug: tool-rabble
          blocks: ["iiex:tool-rabble"]
    - group: "Pipe and canal"
      pages:
        - slug: pipe-riveted
          title: "Riveted piping"
          states:
            pipecap-riveted: ["iiex:pipecap-riveted"]
            pipe-riveted-passthroughbend: ["iiex:pipe-riveted-passthroughbend-*"]
            pipe-riveted-passthrough: ["iiex:pipe-riveted-passthrough-*", "iiex:pipe-riveted-passthroughbanded-*"]
            pipe-riveted-corner: ["iiex:pipe-riveted-corner-*"]
            pipe-riveted-junction-nsweud: ["iiex:pipe-riveted-junction-nsweud"]
            pipe-riveted-xjunction: ["iiex:pipe-riveted-xjunction-*"]
            pipe-riveted-tjunction: ["iiex:pipe-riveted-tjunction-*"]
            pipe-riveted-bend: ["iiex:pipe-riveted-bend-*"]
            pipe-riveted-straight: ["iiex:pipe-riveted-straight-*"]
        - slug: molten-canal
          title: "Molten canal"
          states:
            molten-canal-start: ["iiex:molten-canal-start-*"]
            molten-canal-tap: ["iiex:molten-canal-tap-*"]
            molten-canal-slope: ["iiex:molten-canal-slope-*"]
            molten-canal-xjunction: ["iiex:molten-canal-xjunction-*"]
            molten-canal-tjunction: ["iiex:molten-canal-tjunction-*"]
            molten-canal-bend: ["iiex:molten-canal-bend-*"]
            molten-canal-straight: ["iiex:molten-canal-straight-*"]
        - slug: canalplate
          title: "Canal plate"
          states:
            canalplate: ["iiex:canalplate"]
            canalplateforged: ["iiex:canalplateforged"]
        - slug: pipe-cast
          title: "Cast piping"
          states:
            castpipe-corner: ["iiex:castpipe-corner"]
            castpipe-junction: ["iiex:castpipe-junction"]
            castpipe-xjunction: ["iiex:castpipe-xjunction"]
            castpipe-tjunction: ["iiex:castpipe-tjunction"]
            castpipe-bend: ["iiex:castpipe-bend"]
            castpipe-straight: ["iiex:castpipe-straight"]
            pipecap-cast: ["iiex:pipecap-cast"]
            pipe-cast-passthroughbend: ["iiex:pipe-cast-passthroughbend-*"]
            pipe-cast-passthrough: ["iiex:pipe-cast-passthrough-*", "iiex:pipe-cast-passthroughbanded-*"]
            pipe-cast-corner: ["iiex:pipe-cast-corner-*"]
            pipe-cast-junction-nsweud: ["iiex:pipe-cast-junction-nsweud"]
            pipe-cast-xjunction: ["iiex:pipe-cast-xjunction-*"]
            pipe-cast-tjunction: ["iiex:pipe-cast-tjunction-*"]
            pipe-cast-bend: ["iiex:pipe-cast-bend-*"]
            pipe-cast-straight: ["iiex:pipe-cast-straight-*"]
        - slug: pipe-valve
          blocks: ["iiex:pipe-*-valve-*", "iiex:cast-valve-frame", "iiex:cast-valve-gate", "iiex:castvalvebody-main", "iiex:castvalvebody-main-turned"]
    - group: "Furnace parts"
      pages:
        - slug: tuyere
          title: "Tuyere"
          states:
            cast-tuyere: ["iiex:cast-tuyere"]
            riveted-tuyere: ["iiex:riveted-tuyere"]
        - slug: bandedbrick
          title: "Banded brick"
          blocks: ["iiex:bandedbrick-*", "iiex:bandedbrick-plain-*", "iiex:band", "iiex:band-thin"]
        - slug: hoopedbrick
          title: "Hooped brick"
          blocks: ["iiex:hoop", "iiex:hoop-thin", "iiex:hoopedbrick-*"]
        - slug: pullhook
          blocks: ["iiex:pullhook"]
        - slug: chain-iron
          blocks: ["iiex:chain-iron"]
        - slug: castplate-casing
          blocks: ["iiex:castplate-casing"]
        - slug: binder
          blocks: ["iiex:binder-*"]
        - slug: castbuckstay
          blocks: ["iiex:castbuckstay"]
        - slug: castgratebar
          blocks: ["iiex:castgratebar"]
    - group: "Fasteners"
      pages:
        - slug: rivet
          title: "Rivets"
          blocks: ["iiex:rivet"]
        - slug: bolt
          states:
            boltblank: ["iiex:boltblank"]
            bolt: ["iiex:bolt"]
    - group: "Shafts and gears"
      pages:
        - slug: shaft
          states:
            castshaft: ["iiex:castshaft"]
            castshaft-faced: ["iiex:castshaft-faced"]
            shaft: ["iiex:mpenergy-shaft-main-*"]
        - slug: shaftkey
          blocks: ["iiex:shaftkey"]
        - slug: bush
          states:
            bushblank: ["iiex:bushblank-*"]
            bush: ["iiex:bush-*"]
        - slug: bearing
          states:
            castbearingblock: ["iiex:castbearingblock"]
            bearing: ["iiex:bearing-*"]
        - slug: wallboxmain
          title: "Main through-wall box"
          blocks: ["iiex:@(castiron-wallboxmain-fire|castiron-wallboxmain-black|castiron-wallboxmain-brown|castiron-wallboxmain-cream|castiron-wallboxmain-gray|castiron-wallboxmain-orange|castiron-wallboxmain-red|castiron-wallboxmain-tan|castiron-wallboxmain-slag)-.*", "iiex:@(castiron-wallboxmain-andesite|castiron-wallboxmain-chalk|castiron-wallboxmain-chert|castiron-wallboxmain-conglomerate|castiron-wallboxmain-limestone|castiron-wallboxmain-claystone|castiron-wallboxmain-granite|castiron-wallboxmain-sandstone|castiron-wallboxmain-shale|castiron-wallboxmain-basalt|castiron-wallboxmain-peridotite|castiron-wallboxmain-phyllite|castiron-wallboxmain-slate|castiron-wallboxmain-obsidian|castiron-wallboxmain-kimberlite|castiron-wallboxmain-bauxite|castiron-wallboxmain-suevite|castiron-wallboxmain-whitemarble|castiron-wallboxmain-redmarble|castiron-wallboxmain-greenmarble)-.*", "iiex:cast-wallbox-main"]
        - slug: axlewall
          title: "Timber through-wall box"
          blocks: ["iiex:@(woodenaxlewall-birch|woodenaxlewall-oak|woodenaxlewall-maple|woodenaxlewall-pine|woodenaxlewall-acacia|woodenaxlewall-kapok|woodenaxlewall-baldcypress|woodenaxlewall-larch|woodenaxlewall-redwood|woodenaxlewall-ebony|woodenaxlewall-walnut|woodenaxlewall-purpleheart|woodenaxlewall-aged|woodenaxlewall-veryaged|woodenaxlewall-agedacacia|woodenaxlewall-agedebony|woodenaxlewall-rottenebony)-.*", "iiex:@(woodenaxlewall-andesite|woodenaxlewall-chalk|woodenaxlewall-chert|woodenaxlewall-conglomerate|woodenaxlewall-limestone|woodenaxlewall-claystone|woodenaxlewall-granite|woodenaxlewall-sandstone|woodenaxlewall-shale|woodenaxlewall-basalt|woodenaxlewall-peridotite|woodenaxlewall-phyllite|woodenaxlewall-slate|woodenaxlewall-obsidian|woodenaxlewall-kimberlite|woodenaxlewall-bauxite|woodenaxlewall-suevite|woodenaxlewall-whitemarble|woodenaxlewall-redmarble|woodenaxlewall-greenmarble)-.*", "iiex:@(woodenaxlewall-fire|woodenaxlewall-black|woodenaxlewall-brown|woodenaxlewall-cream|woodenaxlewall-gray|woodenaxlewall-orange|woodenaxlewall-red|woodenaxlewall-tan|woodenaxlewall-slag)-.*"]
        - slug: castcouplingbox
          blocks: ["iiex:castcouplingbox"]
        - slug: disengagingcoupling
          blocks: ["iiex:mpenergy-disengagingcoupling-*"]
        - slug: pinion
          states:
            castgearblankpinion: ["iiex:castgearblankpinion"]
            gearblanksmall-drilled: ["iiex:gearblanksmall-drilled"]
            pinion: ["iiex:pinion"]
        - slug: spurgear
          states:
            castgearblankspur: ["iiex:castgearblankspur"]
            gearblankspur-drilled: ["iiex:gearblankspur-drilled"]
            spurgear: ["iiex:spurgear"]
        - slug: bevelgear
          blocks: ["iiex:mpenergy-bevel-*"]
          states:
            castgearblankbevel: ["iiex:castgearblankbevel"]
            gearblankbevel-bored: ["iiex:gearblankbevel-bored"]
            gearblankbevel-turned: ["iiex:gearblankbevel-turned"]
            bevelgear: ["iiex:bevelgear"]
        - slug: pulley
          title: "Pulleys"
          blocks: ["iiex:@(mpenergy-shaft-pulley1|mpenergy-shaft-pulley2)-.*"]
          states:
            castpulley-1: ["iiex:castpulley-1"]
            castpulley-2-half: ["iiex:castpulley-2-half"]
            castpulley-2: ["iiex:castpulley-2"]
            bored-pulley-1: ["iiex:bored-pulley-1"]
            bored-pulley-2: ["iiex:bored-pulley-2"]
            pulley: ["iiex:pulley-*"]
        - slug: linegear
          title: "Line gears"
          blocks: ["iiex:@(mpenergy-shaft-linegear16|mpenergy-shaft-linegear21|mpenergy-shaft-linegear11)-.*"]
          states:
            castlinegearblank-11: ["iiex:castlinegearblank-11"]
            castlinegearblank-16: ["iiex:castlinegearblank-16"]
            castlinegearblank-21: ["iiex:castlinegearblank-21"]
            linegearblank-11-drilled: ["iiex:linegearblank-11-drilled"]
            linegearblank-16-drilled: ["iiex:linegearblank-16-drilled"]
            linegearblank-21-drilled: ["iiex:linegearblank-21-drilled"]
            linegear: ["iiex:linegear-*"]
        - slug: belt
          blocks: ["iiex:belt"]
    - group: "Breast wheel, flywheel and axle drive"
      pages:
        - slug: breastwheel-ringshroud
          states:
            cast-breastwheel-ringshroud: ["iiex:cast-breastwheel-ringshroud"]
            breastwheel-ringshroud: ["iiex:breastwheel-ringshroud"]
        - slug: breastwheel-shuttle
          states:
            cast-breastwheel-shuttle: ["iiex:cast-breastwheel-shuttle"]
            breastwheel-shuttle: ["iiex:breastwheel-shuttle"]
        - slug: handwheel
          states:
            casthandwheel: ["iiex:casthandwheel"]
            handwheel: ["iiex:handwheel"]
        - slug: flywheel-boss
          states:
            cast-flywheel-boss: ["iiex:cast-flywheel-boss"]
            bored-flywheel-boss: ["iiex:bored-flywheel-boss"]
            flywheel-boss: ["iiex:flywheel-boss"]
        - slug: takeoff-pitwheel
          states:
            cast-takeoff-pitwheel: ["iiex:cast-takeoff-pitwheel"]
            takeoff-pitwheel: ["iiex:takeoff-pitwheel"]
        - slug: takeoff-standard
          states:
            cast-takeoff-standard: ["iiex:cast-takeoff-standard"]
            takeoff-standard: ["iiex:takeoff-standard"]
    - group: "Belly helve"
      pages:
        - slug: bellyhelve-standard
          states:
            cast-bellyhelve-standard: ["iiex:cast-bellyhelve-standard"]
            bellyhelve-standard: ["iiex:bellyhelve-standard"]
        - slug: bellyhelve-helve
          states:
            cast-bellyhelve-helve: ["iiex:cast-bellyhelve-helve"]
            bellyhelve-helve: ["iiex:bellyhelve-helve"]
        - slug: bellyhelve-anvil
          states:
            cast-bellyhelve-anvil: ["iiex:cast-bellyhelve-anvil"]
            bellyhelve-anvil: ["iiex:bellyhelve-anvil"]
        - slug: bellyhelve-camring
          states:
            cast-bellyhelve-camring: ["iiex:cast-bellyhelve-camring"]
            bored-bellyhelve-camring: ["iiex:bored-bellyhelve-camring"]
            bellyhelve-camring: ["iiex:bellyhelve-camring"]
        - slug: bellyhelve-propstand
          states:
            cast-bellyhelve-propstand: ["iiex:cast-bellyhelve-propstand"]
            bellyhelve-propstand: ["iiex:bellyhelve-propstand"]
    - group: "Shared machine parts"
      pages:
        - slug: lever
          blocks: ["iiex:lever"]
        - slug: link
          blocks: ["iiex:link"]
        - slug: rackbar
          blocks: ["iiex:rackbar"]
        - slug: turnedrod-iron
          blocks: ["iiex:turnedrod-iron"]
        - slug: feedscrew
          blocks: ["iiex:feedscrew"]
        - slug: castslide
          blocks: ["iiex:castslide"]
        - slug: castsoleplate-full
          blocks: ["iiex:castsoleplate-full"]
    - group: "Lathe"
      pages:
        - slug: lathe-bedsection
          states:
            castbedsection: ["iiex:castbedsection"]
            lathe-bedsection: ["iiex:lathe-bedsection"]
        - slug: lathe-headstock
          states:
            cast-lathe-headstock: ["iiex:cast-lathe-headstock"]
            lathe-headstock: ["iiex:lathe-headstock"]
        - slug: lathe-poppet
          states:
            cast-lathe-poppet: ["iiex:cast-lathe-poppet"]
            lathe-poppet: ["iiex:lathe-poppet"]
        - slug: lathe-faceplate
          states:
            cast-lathe-faceplate: ["iiex:cast-lathe-faceplate"]
            lathe-faceplate: ["iiex:lathe-faceplate"]
        - slug: lathe-saddle
          states:
            cast-lathe-saddle: ["iiex:cast-lathe-saddle"]
            lathe-saddle: ["iiex:lathe-saddle"]
        - slug: lathe-crossslide
          blocks: ["iiex:lathe-crossslide"]
        - slug: lathe-brackets
          states:
            cast-lathe-brackets: ["iiex:cast-lathe-brackets"]
            lathe-brackets: ["iiex:lathe-brackets"]
        - slug: assembly-lathespindle
          blocks: ["iiex:assembly-lathespindle"]
    - group: "Rolling mill"
      pages:
        - slug: rollingmill-standard
          states:
            cast-rollingmill-standard: ["iiex:cast-rollingmill-standard"]
            shaped-rollingmill-standard: ["iiex:shaped-rollingmill-standard"]
            rollingmill-standard: ["iiex:rollingmill-standard"]
        - slug: rollingmill-pinionstand
          states:
            cast-rollingmill-pinionstand: ["iiex:cast-rollingmill-pinionstand"]
            rollingmill-pinionstand: ["iiex:rollingmill-pinionstand"]
        - slug: rollingmill-chock
          states:
            cast-rollingmill-chock: ["iiex:cast-rollingmill-chock"]
            shaped-rollingmill-chock: ["iiex:shaped-rollingmill-chock"]
            rollingmill-chock: ["iiex:rollingmill-chock"]
        - slug: rollingmill-safetycap
          blocks: ["iiex:rollingmill-safetycap"]
        - slug: rollingmill-screw
          states:
            rollingmill-screwblank: ["iiex:rollingmill-screwblank"]
            rollingmill-screw: ["iiex:rollingmill-screw"]
        - slug: rollingmill-screwbox
          states:
            rollingmill-screwboxblank: ["iiex:rollingmill-screwboxblank"]
            rollingmill-screwboxblank-threaded: ["iiex:rollingmill-screwboxblank-threaded"]
            rollingmill-screwbox: ["iiex:rollingmill-screwbox"]
        - slug: rollingmill-nutplate
          states:
            rollingmill-nutplateblank: ["iiex:rollingmill-nutplateblank"]
            rollingmill-nutplate: ["iiex:rollingmill-nutplate"]
    - group: "Drilling machine"
      pages:
        - slug: drillpress-column
          states:
            cast-drillpress-column: ["iiex:cast-drillpress-column"]
            drillpress-column: ["iiex:drillpress-column"]
        - slug: drillpress-table
          states:
            cast-drillpress-table: ["iiex:cast-drillpress-table"]
            drillpress-table: ["iiex:drillpress-table"]
        - slug: drillpress-head
          states:
            cast-drillpress-head: ["iiex:cast-drillpress-head"]
            drillpress-head: ["iiex:drillpress-head"]
        - slug: drillpress-headfittings
          states:
            cast-drillpress-headfittings: ["iiex:cast-drillpress-headfittings"]
            drillpress-headfittings: ["iiex:drillpress-headfittings"]
        - slug: drillpress-sleeve
          states:
            cast-drillpress-sleeve: ["iiex:cast-drillpress-sleeve"]
            drillpress-sleeve: ["iiex:drillpress-sleeve"]
        - slug: drillpress-headcone
          states:
            cast-drillpress-headcone: ["iiex:cast-drillpress-headcone"]
            drillpress-headcone: ["iiex:drillpress-headcone"]
        - slug: drillpress-basecone
          states:
            cast-drillpress-basecone: ["iiex:cast-drillpress-basecone"]
            drillpress-basecone: ["iiex:drillpress-basecone"]
        - slug: drillpress-brackets
          states:
            cast-drillpress-brackets: ["iiex:cast-drillpress-brackets"]
            drillpress-brackets: ["iiex:drillpress-brackets"]
        - slug: assembly-drillspindle
          blocks: ["iiex:assembly-drillspindle"]
    - group: "Shaping machine"
      pages:
        - slug: shaper-ways
          states:
            cast-shaper-ways: ["iiex:cast-shaper-ways"]
            shaper-ways: ["iiex:shaper-ways"]
        - slug: shaper-ram
          states:
            cast-shaper-ram: ["iiex:cast-shaper-ram"]
            shaper-ram: ["iiex:shaper-ram"]
        - slug: shaper-toolhead
          states:
            cast-shaper-toolhead: ["iiex:cast-shaper-toolhead"]
            shaper-toolhead: ["iiex:shaper-toolhead"]
        - slug: shaper-saddle
          blocks: ["iiex:shaper-saddle"]
        - slug: assembly-shapercrank
          blocks: ["iiex:assembly-shapercrank"]
    - group: "Cutters, rolls and dies"
      pages:
        - slug: machinecutter
          blocks: ["iiex:machinecutter-*", "iiex:spentmachinecutter-*"]
        - slug: castrollerblank
          blocks: ["iiex:castrollerblank"]
        - slug: roll-flat-top
          blocks: ["iiex:roll-flat-top"]
        - slug: roll-flat-bottom
          blocks: ["iiex:roll-flat-bottom"]
        - slug: roll-flatwide
          blocks: ["iiex:roll-flatwide"]
        - slug: roll-grooved-top
          blocks: ["iiex:roll-grooved-top"]
        - slug: roll-grooved-bottom
          blocks: ["iiex:roll-grooved-bottom"]
        - slug: rollset
          title: "Roll sets"
          blocks: ["iiex:rollset-*"]
        - slug: shearblade
          title: "Shear blades"
          blocks: ["iiex:shearblade-*"]
        - slug: nailcutters
          blocks: ["iiex:nailcutters"]
        - slug: die
          title: "Heading dies"
          blocks: ["iiex:die-*"]
        - slug: threaddie
          title: "Thread dies"
          blocks: ["iiex:threaddie-*", "iiex:spentthreaddie-*"]
        - slug: machinedrill
          blocks: ["iiex:machinedrill-*", "iiex:spentmachinedrill-*"]
    - group: "Building"
      pages:
        - slug: column
          title: "Columns"
          states:
            castcolumn-square-base: ["iiex:castcolumn-square-base"]
            castcolumn-square-shaft: ["iiex:castcolumn-square-shaft"]
            castcolumn-square-head: ["iiex:castcolumn-square-head"]
            castcolumn-round-base: ["iiex:castcolumn-round-base"]
            castcolumn-round-shaft: ["iiex:castcolumn-round-shaft"]
            castcolumn-round-head: ["iiex:castcolumn-round-head"]
            castflange-square: ["iiex:castflange-square"]
            castflange-round: ["iiex:castflange-round"]
            castiron-column: ["iiex:castiron-column-*"]
        - slug: beam
          states:
            castendplate: ["iiex:castendplate"]
            castbeam: ["iiex:castbeam"]
            castiron-beam: ["iiex:castiron-beam-*"]
        - slug: bracket
          states:
            castbracket: ["iiex:castbracket"]
            castiron-bracket: ["iiex:castiron-bracket-*"]
        - slug: castplate-chequer
          blocks: ["iiex:castplate-chequer"]
        - slug: floor
          blocks: ["iiex:castiron-floor-*"]
        - slug: grating
          blocks: ["iiex:castiron-grating"]
        - slug: railing
          title: "Railing"
          blocks: ["iiex:castiron-rakingrailing-*"]
          states:
            caststanchion: ["iiex:caststanchion"]
            castrailing-raking: ["iiex:castrailing-raking"]
            castnewel: ["iiex:castnewel"]
            castiron-railing: ["iiex:castiron-railing", "iiex:castiron-railing-*"]
        - slug: stairs
          blocks: ["iiex:castiron-stairs-*"]
        - slug: gratestairs
          blocks: ["iiex:castiron-gratestairs-*"]
        - slug: wallbox
          states:
            castwallbox: ["iiex:castwallbox"]
            castiron-wallbox: ["iiex:castiron-wallbox-*"]
        - slug: slag-bricks
          title: "Slag bricks"
          states:
            slag-brickstairs: ["iiex:slag-brickstairs-*"]
            slag-brickslab: ["iiex:slag-brickslab-*"]
            slag-bricks: ["iiex:slag-bricks"]
        - slug: slag-path
          title: "Slag path"
          states:
            slag-pathstairs: ["iiex:slag-pathstairs-*"]
            slag-pathslab: ["iiex:slag-pathslab-*"]
            slag-path: ["iiex:slag-path-*"]
  materials:
    - group: "Ore and burden"
      pages:
        - slug: ironore
          title: "Ironstone and massive hematite"
          blocks: ["iiex:seamore-*", "iiex:crackedore-*", "iiex:looseore-*"]
          states:
            hematite-massive-lump: ["iiex:hematite-massive-lump"]
            hematite-massive-crushed: ["iiex:hematite-massive-crushed"]
            ore-ironstone: ["iiex:ore-ironstone"]
            crushed-ironstone: ["iiex:crushed-ironstone"]
        - slug: crushed-limestone
          blocks: ["iiex:crushed-limestone"]
        - slug: burden
          blocks: ["iiex:burden"]
    - group: "Pig and cast iron"
      pages:
        - slug: pig
          title: "Pig iron"
          blocks: ["iiex:pigworkitem-*"]
          states:
            metalbit-pigiron: ["iiex:metalbit-pigiron"]
            metalchunk-pigiron: ["iiex:metalchunk-pigiron"]
            ingot-pigiron: ["iiex:ingot-pigiron"]
            pig: ["iiex:pig"]
        - slug: castiron
          title: "Cast iron"
          states:
            metalbit-castiron: ["iiex:metalbit-castiron"]
            ingot-castiron: ["iiex:ingot-castiron"]
        - slug: setiron
          title: "Set iron"
          states:
            metallump-pigiron: ["iiex:metallump-pigiron"]
            metallump-decarburizediron: ["iiex:metallump-decarburizediron"]
            metalchunk-decarburizediron: ["iiex:metalchunk-decarburizediron"]
            metalbit-decarburizediron: ["iiex:metalbit-decarburizediron"]
        - slug: hearthmetal
          title: "Hearth pool and puddle"
          blocks: ["iiex:hearthmetal-*", "iiex:moltenpuddle"]
    - group: "Slag and cuttings"
      pages:
        - slug: slag
          title: "Slag"
          blocks: ["iiex:slagheap"]
          states:
            powderedslag: ["iiex:powderedslag"]
            slag: ["iiex:slag"]
        - slug: slagbrick
          blocks: ["iiex:slagbrick"]
        - slug: cuttings
          title: "Cuttings"
          blocks: ["iiex:cuttings-*"]
    - group: "Sand and boards"
      pages:
        - slug: patternboard
          blocks: ["iiex:patternboard"]
        - slug: greensand
          blocks: ["iiex:greensand"]
    - group: "Puddled iron"
      pages:
        - slug: puddlingfettle
          states:
            millscale: ["iiex:millscale"]
            tapcinder: ["iiex:tapcinder"]
            puddlingfettle: ["iiex:puddlingfettle"]
        - slug: stock-bloom
          blocks: ["iiex:shingleworkitem-*"]
          states:
            puddled-ironball: ["iiex:puddled-ironball"]
            stock-bloom: ["iiex:stock-bloom"]
        - slug: bloompile
          title: "Bloom piles"
          states:
            stock-bloompilerod: ["iiex:stock-bloompilerod"]
            stock-bloompile4: ["iiex:stock-bloompile4"]
            stock-bloompile2: ["iiex:stock-bloompile2"]
    - group: "Bar and plate"
      pages:
        - slug: merchantbar
          blocks: ["iiex:stock-merchantbar"]
          states:
            merchantbar: ["iiex:merchantbar"]
        - slug: squarebar
          blocks: ["iiex:stock-squarebar"]
          states:
            squarebar: ["iiex:squarebar"]
        - slug: barpile
          title: "Bar piles"
          states:
            stock-pile2: ["iiex:stock-pile2"]
            stock-pile4: ["iiex:stock-pile4"]
        - slug: stock-rodpile
          states:
            merchantbarhalf: ["iiex:merchantbarhalf"]
            squarebarhalf: ["iiex:squarebarhalf"]
            stock-rodpile: ["iiex:stock-rodpile"]
        - slug: smallsquarehalf
          blocks: ["iiex:smallsquarehalf"]
        - slug: smallsquare
          blocks: ["iiex:stock-smallsquare"]
          states:
            smallsquare: ["iiex:smallsquare"]
        - slug: headingrod
          blocks: ["iiex:headingrod"]
        - slug: nailplate
          blocks: ["iiex:stock-platebar"]
          states:
            platebar: ["iiex:platebar"]
            nailplate: ["iiex:nailplate"]
---

Which page each family is on: kind, group, page. The order of the file is the order of the sidebar, the home's cards and Previous and Next:
the groups follow the guide, a group's pages the order they are needed in. Read by the content build; every current family is on exactly one page.

`states` are the forms of the page's thing that a player holds, rough to finished; the page opens on the last one. `blocks` are the thing itself when
it has no such forms, the pieces that go into it as they are cast or smithed, and what exists only in the world or half worked.

A casting or forging that is worked before it is built in has a page of its own; one that is built in as it is stands on the page of the thing it is for,
or has a page when more than one thing takes it.
