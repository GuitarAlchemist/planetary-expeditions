# External planetary reference sources (discovery and rights gate)

These are candidate scientific inputs, not runtime assets. Keep raw and
derived data outside Git in the ignored artifacts/ or data/cache/ tree.
A noncommercial project is not a blanket redistribution authorization.
Before publishing any source or derived mesh, image, texture or data
package, check the specific product's terms and third-party rights,
retain source URL/product ID/version, credit, changes, licence, digest,
and intended use. If rights are unclear, only publish our code, method,
and links; keep the data/derivative local. No institutional endorsement.

| Source | Lego role | Status |
|---|---|---|
| [ESA HRSC Jezero](https://www.esa.int/articles/about-us/directorates/science/mars-express/an-interactive-map-to-explore-jezero-crater) | regional topography/color, HMC30 reference registered with CTX and HiRISE | Catalogued; [DLR download](https://hrscteam.dlr.de/HMC30) not retrieved; verify product terms and align vertical datum |
| [ESA CaSSIS calibrated](https://esdcdoi.esac.esa.int/doi/html/data/planetary/EXOMARS-2016/em16_tgo_cas_calibrated.html) | 4.5 m/pixel targeted orbital stereo/color; geological context | Catalogued; ESA record indicates CC BY-NC 3.0 IGO, verify item and attribution; no game-scale stones |
| [ESA Mars Express Phobos stereo](https://www.esa.int/Science_Exploration/Space_Science/Mars_Express/Mars_Express_acquires_sharpest_images_of_martian_moon_Phobos) | independent crater/groove reference at m-scale | Catalogued; no DTM imported |
| [ESA OMEGA global maps](https://esdcdoi.esac.esa.int/doi/html/data/planetary/MARS-EXPRESS/MEX-M-OMEGA-5-DDR-GLOBAL-MAPS.html), [cloud maps](https://esdcdoi.esac.esa.int/doi/html/data/planetary/MARS-EXPRESS/MEX-M-OMEGA-5-DDR-H2OCLOUDS-MAPS.html) | regional mineral/atmosphere priors | Catalogued; no PBR albedo inferred |
| [CNES SuperCam](https://cnes.fr/projets/supercam) / [PDS scientific archive](https://pds-geosciences.wustl.edu/missions/mars2020/supercam.htm) | radiance, microscopic heterogeneous material and mineral evidence, calibrated spectra, annotated locations | First actual browse pair retrieved; not intrinsic quantities, no distribution yet |
| [Mastcam-Z photometry archive](https://pds-geosciences.wustl.edu/missions/mars2020/m2020_mastcamz_photometry.htm) | calibrated radiance/radiance factor and incidence/emission/phase angles to separate lighting from material | Catalogued; retrieve matching target before comparison |

## First SuperCam witness: Hedgehog Sol 37, mosaic v2.0

[Original archive directory](https://pds-geosciences.wustl.edu/m2020/urn-nasa-pds-mars2020_supercam/data_special_rmi/sol_00037/).
The fused browse and annotated version reference exactly the same three
calibrated RMI data products (SCAM01037, observations 01p, 05p, 10p).
The fused browse product has a captioned scale bar and observation distance;
the annotated product marks measurement locations. Use the second product
only to identify excluded regions and compare display-processing sensitivity.
Neither product measures roughness/BRDF or material albedo by itself.
PDS XML Product_Browse version 2.0, no per-file licence stated in label.
Raw calibrated RMI and spectra must be matched before using spectra as
constraints. Do not infer material color directly from display RGB.

SHA256:
- fused PNG 0959a2edb58976b40678731c0f55eae42afcc0f36505fabaa3da7d44fb29a099
- fused XML a250b4c45e91f19a26f8053e8695618caf99ba62e680e5a5d17f74e498a737a2
- annotated PNG 6d5067d1fcdd020e97f2244e3494b324975167979c9d215cf1e8b212f49e12ea
- annotated XML f3950a8b8b11dbf4d1831cac81c0bd82b82d6db6d67a71c9563dd5b02595e81d

These are public product identifiers and exact byte pins, not image samples.
Inputs, derived recipes, previews and measured output values remain local in
ignored artifacts. Exact credits and redistribution rights must be resolved
at product/team level before any external publication of those materials.

## Official terms to review with each product

- [ESA image/video terms](https://www.esa.int/terms-and-conditions/terms-and-conditions-for-images-and-videos): specific terms separate from scientific archive licenses. Check actual rights on dataset DOI.
- [ESA website terms](https://www.esa.int/terms-and-conditions/): retain attribution and rights notices.
- [CNES contact for CNES-copyrighted imagery](https://cnes.fr/en/contact) and [legal notices](https://cnes.fr/mentions-legales): do not treat website images as automatically licensed to republish.
- [NASA JPL image use policy](https://www.jpl.nasa.gov/jpl-image-use-policy/): credit and third-party exceptions. PDS access is not proof of rights over every downstream asset.
- Scientific data licences do not automatically cover website illustrations, logos, or other third-party assets.
