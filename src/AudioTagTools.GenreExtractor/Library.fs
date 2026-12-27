module GenreExtractor.Library

open ArgValidation
open Errors
open Exporting
open IO
open Shared.TagLibrary
open Shared.Types
open Shared.IO
open CCFSharpUtils.IO
open CCFSharpUtils.Operators
open CCFSharpUtils.Text
open FSharpPlus

// The separator character should be rare and extremely unlikely to appear in files' tags.
let private separator = "＼"

let private run args : Result<unit, CommandError> =
    monad {
        let! tagLibFile, genreFile = validate args

        let! oldGenres = readGenres genreFile |-- printOldSummary
        let! tagJson = File.readText' tagLibFile |!! FileReadError |>> Json
        let! tags = parseJsonToNonEmptyTags tagJson  |!! TagParseError |-- printTagCount
        let! newGenres = generateGenreData separator tags

        printChanges String.formatInt oldGenres newGenres

        if genreFile.Exists then
            do! backUpFile genreFile
                |>> printfn "Created backup file \"%O\"." // %O formats with ToString().
                |!! FileWriteError

        return! newGenres
                |> File.writeLines' genreFile
                |!! FileWriteError
    }

let start args : Result<string, string> =
    match run args with
    | Ok ()   -> Ok "Finished exporting genres successfully."
    | Error e -> Error (message e)
