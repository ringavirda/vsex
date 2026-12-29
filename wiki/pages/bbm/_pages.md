---
kinds:
  machines:
    - group: "Air and power"
      pages:
        - slug: blower
          title: "Bagge Blowing Machine"
          blocks: ["bbm:@(blower-fire|blower-black|blower-brown|blower-cream|blower-gray|blower-orange|blower-red|blower-tan|blower-clinker)-.*"]
  parts:
    - group: "Diagrams, patterns and cores"
      pages:
        - slug: diagram
          title: "Diagram"
          tackle: true
          blocks: ["bbm:diagram-*"]
        - slug: pattern
          title: "Pattern"
          tackle: true
          blocks: ["bbm:pattern-*"]
        - slug: core
          title: "Core boxes and cores"
          states:
            corebox: ["bbm:corebox-*"]
            greensandcore: ["bbm:greensandcore-*"]
            drysandcore: ["bbm:drysandcore-*"]
    - group: "Blowing machine parts"
      pages:
        - slug: blower-soleplate
          blocks: ["bbm:cast-blower-soleplate"]
        - slug: blower-crosssole
          blocks: ["bbm:cast-blower-crosssole"]
        - slug: blower-framehalf
          blocks: ["bbm:cast-blower-framehalf"]
        - slug: blower-throw
          states:
            cast-blower-throw: ["bbm:cast-blower-throw"]
            blower-throw-turned: ["bbm:blower-throw-turned"]
            blower-throw: ["bbm:blower-throw"]
        - slug: blower-crankwheel
          states:
            cast-blower-crankwheel: ["bbm:cast-blower-crankwheel"]
            blower-crankwheel-bored: ["bbm:blower-crankwheel-bored"]
            blower-crankwheel: ["bbm:blower-crankwheel"]
        - slug: blower-guide
          states:
            cast-blower-guide: ["bbm:cast-blower-guide"]
            blower-guide: ["bbm:blower-guide"]
        - slug: blower-toprail
          blocks: ["bbm:cast-blower-toprail"]
        - slug: blower-rod
          states:
            cast-blower-rod: ["bbm:cast-blower-rod"]
            blower-rod-bored: ["bbm:blower-rod-bored"]
            blower-rod: ["bbm:blower-rod"]
        - slug: blower-crosshead
          states:
            cast-blower-crosshead: ["bbm:cast-blower-crosshead"]
            blower-crosshead-planed: ["bbm:blower-crosshead-planed"]
            blower-crosshead: ["bbm:blower-crosshead"]
        - slug: blower-deck
          blocks: ["bbm:cast-blower-deck"]
        - slug: blower-piston
          states:
            cast-blower-piston: ["bbm:cast-blower-piston"]
            blower-piston: ["bbm:blower-piston"]
        - slug: blower-barrel
          states:
            cast-blower-barrel: ["bbm:cast-blower-barrel"]
            blower-barrel: ["bbm:blower-barrel"]
        - slug: blower-cover
          blocks: ["bbm:cast-blower-cover"]
---
