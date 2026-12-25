namespace Planetary.Lego

open System
open System.IO
open System.Reflection
open Microsoft.FSharp.Core.CompilerServices
open Microsoft.FSharp.Quotations
open ProviderImplementation.ProvidedTypes
open LegoGraphSpec
open LegoGraphJson

// Phantom port types make wrong connections visible to the F# compiler.
// A NodeRef is an authoring handle, not a trusted runtime observation.
type GeometryPort = private GeometryPort of unit
type ScaleProfilePort = private ScaleProfilePort of unit
type SolarProxyPort = private SolarProxyPort of unit
type IntrinsicMaterialPort = private IntrinsicMaterialPort of unit
type ReconstructionRecipePort = private ReconstructionRecipePort of unit
type WorldGeometryPort = private WorldGeometryPort of unit
type WorldRecipePort = private WorldRecipePort of unit
type GeometryFamilyMapPort = private GeometryFamilyMapPort of unit
type MapEvidencePort = private MapEvidencePort of unit
type SpectralReferenceLibraryPort = private SpectralReferenceLibraryPort of unit
type SpectralEvidencePort = private SpectralEvidencePort of unit
type GeometrySeedBankPort = private GeometrySeedBankPort of unit
type GeometrySeedEvidencePort = private GeometrySeedEvidencePort of unit
type PhotoContrastRecipePort = private PhotoContrastRecipePort of unit
type PhotoContrastEvidencePort = private PhotoContrastEvidencePort of unit
type IllustrativePlanPort = private IllustrativePlanPort of unit

type NodeRef<'Port>(id:string, block:string) =
    member _.Id = id
    member _.Block = block

[<TypeProvider>]
type LegoGraphProvider(config:TypeProviderConfig) as this =
    inherit TypeProviderForNamespaces(config)
    let ns = "Planetary.Lego"
    let assembly = Assembly.GetExecutingAssembly()
    let provided = ProvidedTypeDefinition(assembly,ns,"Graph",Some typeof<obj>,hideObjectMethods=true)

    let portType = function
        | Geometry -> typeof<NodeRef<GeometryPort>>
        | ScaleProfile -> typeof<NodeRef<ScaleProfilePort>>
        | SolarProxy -> typeof<NodeRef<SolarProxyPort>>
        | IntrinsicMaterial -> typeof<NodeRef<IntrinsicMaterialPort>>
        | ReconstructionRecipe -> typeof<NodeRef<ReconstructionRecipePort>>
        | WorldGeometry -> typeof<NodeRef<WorldGeometryPort>>
        | WorldRecipe -> typeof<NodeRef<WorldRecipePort>>
        | GeometryFamilyMap -> typeof<NodeRef<GeometryFamilyMapPort>>
        | MapEvidence -> typeof<NodeRef<MapEvidencePort>>
        | SpectralReferenceLibrary -> typeof<NodeRef<SpectralReferenceLibraryPort>>
        | SpectralEvidence -> typeof<NodeRef<SpectralEvidencePort>>
        | GeometrySeedBank -> typeof<NodeRef<GeometrySeedBankPort>>
        | GeometrySeedEvidence -> typeof<NodeRef<GeometrySeedEvidencePort>>
        | PhotoContrastRecipe -> typeof<NodeRef<PhotoContrastRecipePort>>
        | PhotoContrastEvidence -> typeof<NodeRef<PhotoContrastEvidencePort>>
        | IllustrativePlan -> typeof<NodeRef<IllustrativePlanPort>>

    do
        provided.AddXmlDoc("Read a local Lego graph file, validate its typed topology, and expose node handles. Runtime data is checked separately.")
        provided.DefineStaticParameters(
            [ProvidedStaticParameter("File",typeof<string>)],
            fun name args ->
                let path=Path.GetFullPath(Path.Combine(config.ResolutionFolder,unbox<string> args[0]))
                let plan=readGraph path
                let ports=match validateStructure plan with Ok p->p | Error e->failwith ("Lego graph: "+e)
                let result=ProvidedTypeDefinition(assembly,ns,name,Some typeof<obj>,hideObjectMethods=true)
                result.AddMember(ProvidedProperty("Root",typeof<string>,isStatic=true,getterCode=(fun _ -> Expr.Value(plan.Root))))
                for n in plan.Nodes do
                    let t=portType ports[n.Id]
                    let constructor=t.GetConstructor([|typeof<string>;typeof<string>|])
                    let nodeId=n.Id
                    let block=n.Block.Name+"@"+string n.Block.Version
                    let property=ProvidedProperty(nodeId,t,isStatic=true,
                                     getterCode=(fun _ -> Expr.NewObject(constructor,[Expr.Value(nodeId);Expr.Value(block)])))
                    property.AddXmlDoc(block+" outputs "+string ports[nodeId])
                    result.AddMember(property)
                result)
        this.AddNamespace(ns,[provided])

[<assembly:TypeProviderAssembly>]
do ()


