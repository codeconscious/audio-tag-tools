module DuplicateFinder.Library

open Errors
open ArgValidation
open IO
open Tags
open Settings
open Shared.Types
open CCFSharpUtils.IO
open CCFSharpUtils.Operators
open FSharpPlus

let private run args : Result<unit, CommandError> =
    monad {
        let! (settingsFile, tagLibFile) = validate args

        let readToJson file = File.readText' file |!! FileReadError >>= lmap Json Ok
        let! settings = readToJson settingsFile >>= parseToSettings
        let! libTags  = readToJson tagLibFile   >>= parseToTags

        printSummary settings

        let! duplicates =
           libTags
           |-  printCount "Total file count:    "
           |>  discardExcluded settings.ExclusionPatterns
           |-- printCount "Filtered file count: "
           |>> findDuplicates settings
           |-- printDuplicates

        return! savePlaylist settings duplicates
    }

let start args : Result<string, string> =
    match run args with
    | Ok ()   -> Ok "Finished searching successfully."
    | Error e -> Error (message e)
