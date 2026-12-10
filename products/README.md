# Product photos

Photos of the sample products. `database/tools/generate_seed.py` resizes them (and cuts the PVC fittings out of
photo 01) and stores them in the `product_images` table through `database/02_seed.sql`, so every seeded product
has a photo in the app. Photos added later in the app (Add / Edit product) are stored in the database only.

| Photo | Seeded products (SKU) | Category |
|---|---|---|
| [01-pvc-pipe-fittings.png](01-pvc-pipe-fittings.png) | Blue PVC coupling, elbow 90° (1/2 and 3/4 in), elbow 45°, tee, threaded tee, threaded elbow, cap, plug, male adaptor, female adaptor, union patente, ball valve (`PVC-CPL-12` … `PVC-BV-12`) | Plumbing |
| [02-polyethylene-water-tank.png](02-polyethylene-water-tank.png) | Bestank polyethylene water tank 500 L and 1000 L (`TNK-PE-500`, `TNK-PE-1000`) | Plumbing |
| [03-coco-lumber.png](03-coco-lumber.png) | Coco lumber 2x2, 2x3 and 2x4 in x 10 ft (`LBR-CC-2X2`, `LBR-CC-2X3`, `LBR-CC-2X4`) | Lumber & Wood |
| [04-pe-water-pipe-rolls.png](04-pe-water-pipe-rolls.png) | PE water pipe 1/2 in SDR-11, black, sold per meter (`PE-12-SDR11`) | Plumbing |
| [05-common-wire-nails.png](05-common-wire-nails.png) | Common wire nails 2, 3 and 4 in, per kg (`CWN-2IN`, `CWN-3IN`, `CWN-4IN`) | Steel & Rebar |
| [06-self-tapping-screws.png](06-self-tapping-screws.png) | Lotus self-tapping screw ST3.5 x 19 mm, 50 pcs/pack (`SCR-ST3519`) | Steel & Rebar |
| [07-work-gloves.png](07-work-gloves.png) | Ingco work gloves, synthetic leather, XL, per pair (`SFT-GLV-XL`) | Safety Gear |
| [08-hacksaw.png](08-hacksaw.png) | Hacksaw frame 12 in with 24 TPI blade, and spare blades (`TL-HKS12`, `TL-HKB12`) | Tools |
| [09-portland-cement.jpg](09-portland-cement.jpg) | Portland Cement Type 1 40 kg (`CEM-PC40`) | Cement & Aggregates |
| [10-washed-sand.jpg](10-washed-sand.jpg) | Washed sand (`AGG-SAND`) | Cement & Aggregates |
| [11-gravel.jpg](11-gravel.jpg) | Gravel 3/4 in (`AGG-GRV34`) | Cement & Aggregates |
| [12-concrete-hollow-block.jpg](12-concrete-hollow-block.jpg) | Concrete hollow block 4 in (`CHB-4IN`) | Cement & Aggregates |
| [13-deformed-steel-bars.jpg](13-deformed-steel-bars.jpg) | Deformed bars 10, 12 and 16 mm (`RB-10MM`, `RB-12MM`, `RB-16MM`) | Steel & Rebar |
| [14-tie-wire.jpg](14-tie-wire.jpg) | Tie wire #16 (`TW-16`) | Steel & Rebar |
| [15-pvc-pipe.jpg](15-pvc-pipe.jpg) | PVC pipe 1/2, 3/4 and 1 in x 3 m (`PVC-12-3M`, `PVC-34-3M`, `PVC-1-3M`) | Plumbing |
| [16-teflon-tape.jpg](16-teflon-tape.jpg) | Teflon tape (`PLM-TEF`) | Plumbing |
| [17-gate-valve.jpg](17-gate-valve.jpg) | Gate valve 1/2 in (`PLM-GV12`) | Plumbing |
| [18-electrical-wire.jpg](18-electrical-wire.jpg) | THHN stranded wire 3.5 mm² (`ELE-THHN35`) | Electrical |
| [19-duplex-outlet.jpg](19-duplex-outlet.jpg) | Duplex convenience outlet (`ELE-DCO`) | Electrical |
| [20-led-bulb.jpg](20-led-bulb.jpg) | LED bulb 9W daylight (`ELE-LED9W`) | Electrical |
| [21-latex-paint.jpg](21-latex-paint.jpg) | Latex paint white 4 L (`PNT-LTX-W4`) | Paints |
| [22-enamel-paint.jpg](22-enamel-paint.jpg) | Quick-dry enamel black 1 L (`PNT-QDE-B1`) | Paints |
| [23-claw-hammer.jpg](23-claw-hammer.jpg) | Claw hammer 16 oz (`TL-HAM16`) | Tools |

## Credits

Photos 01–08 were supplied with the project. Photos 09–23 are from Wikimedia Commons and are used under the
licenses below; they were resized, and 18 was cropped to the wire reels.

| Photo | Original | Author | License |
|---|---|---|---|
| 09-portland-cement.jpg | [Worek cementu.jpg](https://commons.wikimedia.org/wiki/File:Worek_cementu.jpg) | Anwar2 | CC BY-SA 3.0 |
| 10-washed-sand.jpg | [Pile of Sand for Building in Anambra State.jpg](https://commons.wikimedia.org/wiki/File:Pile_of_Sand_for_Building_in_Anambra_State.jpg) | Johnnybam | CC BY-SA 4.0 |
| 11-gravel.jpg | [Gravel Pile - geograph.org.uk - 8067081.jpg](https://commons.wikimedia.org/wiki/File:Gravel_Pile_-_geograph.org.uk_-_8067081.jpg) | Dave Thompson | CC BY-SA 2.0 |
| 12-concrete-hollow-block.jpg | [Concrete-block,japan.JPG](https://commons.wikimedia.org/wiki/File:Concrete-block,japan.JPG) | katorisi | CC BY 2.5 |
| 13-deformed-steel-bars.jpg | [A bunch of rebar up close.jpg](https://commons.wikimedia.org/wiki/File:A_bunch_of_rebar_up_close.jpg) | W.carter | CC BY-SA 4.0 |
| 14-tie-wire.jpg | [Binding Wire for Construction in Awka.jpg](https://commons.wikimedia.org/wiki/File:Binding_Wire_for_Construction_in_Awka.jpg) | Johnnybam | CC BY-SA 4.0 |
| 15-pvc-pipe.jpg | [Pvc-o-pipes.jpg](https://commons.wikimedia.org/wiki/File:Pvc-o-pipes.jpg) | Yamiyami123 | CC BY 4.0 |
| 16-teflon-tape.jpg | [PTFE-Band.jpg](https://commons.wikimedia.org/wiki/File:PTFE-Band.jpg) | Dr. Reiner Düren aka (RedPiranha) | CC BY-SA 3.0 |
| 17-gate-valve.jpg | [Valve.jpg](https://commons.wikimedia.org/wiki/File:Valve.jpg) | Heather Smith | CC BY 3.0 |
| 18-electrical-wire.jpg | [DZ6 2542 A narrow cluttered electronics shop aisle lined with shelves of components spools of wire and glass display cases overflowing with parts.jpg](https://commons.wikimedia.org/wiki/File:DZ6_2542_A_narrow_cluttered_electronics_shop_aisle_lined_with_shelves_of_components_spools_of_wire_and_glass_display_cases_overflowing_with_parts.jpg) | PattayaPatrol | CC BY-SA 4.0 |
| 19-duplex-outlet.jpg | [Inverted is power socket variant.jpg](https://commons.wikimedia.org/wiki/File:Inverted_is_power_socket_variant.jpg) | Sonny doe | CC BY-SA 4.0 |
| 20-led-bulb.jpg | [Verbatim LED light bulb.jpg](https://commons.wikimedia.org/wiki/File:Verbatim_LED_light_bulb.jpg) | Jiří Sedláček | CC BY-SA 4.0 |
| 21-latex-paint.jpg | [Paint bucket and brush.jpg](https://commons.wikimedia.org/wiki/File:Paint_bucket_and_brush.jpg) | Ionenlaser | CC0 |
| 22-enamel-paint.jpg | [Old Paint Pot (5346952113).jpg](https://commons.wikimedia.org/wiki/File:Old_Paint_Pot_(5346952113).jpg) | Martin Reynolds | CC BY-SA 2.0 |
| 23-claw-hammer.jpg | [Magnum 25116 claw hammer (cropped).jpg](https://commons.wikimedia.org/wiki/File:Magnum_25116_claw_hammer_(cropped).jpg) | Santeri Viinamäki | CC BY-SA 4.0 |
