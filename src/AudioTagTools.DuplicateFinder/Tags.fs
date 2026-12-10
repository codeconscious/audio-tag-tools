module DuplicateFinder.Tags

open Errors
open Settings
open Shared
open Shared.TagLibrary
open FSharpPlus
open FSharpPlus.Data
open CCFSharpUtils
open CCFSharpUtils.Collections
open CCFSharpUtils.Operators
open CCFSharpUtils.Text
open System
open System.IO
open System.Text.RegularExpressions

module NList = NonEmptyList

let parseToTags json =
    json |> parseJsonToNonEmptyTags |!! TagParseError

let printCount description (tags: LibraryTags nlist) =
    printfn $"%s{description}%s{String.formatInt tags.Length}"

/// Filters out tags containing artists or titles specified in the exclusion patterns.
let discardExcluded exclusionPatterns libTagList : Result<LibraryTags nlist, CommandError> =

    let rgxOptions = RegexOptions.IgnoreCase

    let isExcluded tags =
        let (|ArtistTitlePair|ArtistOnly|TitleOnly|Invalid|) (pattern: ExclusionPattern) =
            match pattern.Artist, pattern.Title with
            | Some a, Some t -> ArtistTitlePair (a, t)
            | Some a, None   -> ArtistOnly a
            | None,   Some t -> TitleOnly t
            | _ -> Invalid

        let containsArtist artistPattern =
            [ tags.AlbumArtists; tags.Artists ]
            |> List.concat
            |> List.exists (fun artist -> Regex.IsMatch(artist, artistPattern, rgxOptions))

        let titleStartsWith pattern =
            Regex.IsMatch(tags.Title, pattern, rgxOptions)

        let checkIfExcluded = function
            | ArtistTitlePair (a, t) -> containsArtist a && titleStartsWith t
            | ArtistOnly a           -> containsArtist a
            | TitleOnly  t           -> titleStartsWith t
            | Invalid                -> false

        exclusionPatterns |> Array.exists checkIfExcluded

    libTagList
    |> NList.tryFilter (not << isExcluded)
    |> Option.toResultWith NoFilesRemainAfterFiltering

/// Returns a normalized string of two concatenated items:
/// (1) The artist name that should be used for artist grouping when searching for duplicates.
///     If the artist appears in any "equivalent artist" group, then the first equivalent artist
///     name from that group will be prioritized over the track's artist name.
/// (2) The track title.
/// The string is intended to be used solely for track grouping.
let private sanitizedTrackGroupingName (settings: Settings) fileTags =
    let scrubText patterns =
        Rgx.scrubMatches patterns
        >> String.stripWhiteSpace
        >> String.stripPunctuation
        >> String.stripDiacritics

    let artist =
        let equivalentArtistIfAny artist =
            settings.EquivalentArtists
            |> Array.tryFind (Array.contains artist)
            |> option Array.head artist

        fileTags
        |> mainArtistSummary String.Empty
        |> equivalentArtistIfAny
        |> scrubText settings.ArtistReplacementPatterns

    let title = fileTags.Title |> scrubText settings.TitleReplacementPatterns

    $"{artist}{title}".ToLowerInvariant()

let findDuplicates settings tags : DuplicateTags option =
    monad {
        let! filtered = tags |> NList.tryFilter hasArtistAndTitle

        let! groupedDupes =
            filtered
            |> NList.groupBy (sanitizedTrackGroupingName settings)
            |> NList.tryFilter (snd >> NList.hasMultiple)

        return
            groupedDupes
            |> sortBy fst
            |> NList.map (snd >> sortBy _.Title.Length)
    }

let printDuplicates groupedTracksOpt : unit =
    let printfGray = printfColor ConsoleColor.DarkGray

    let printGroup index (tagList: LibraryTags nlist) : unit =
        let artistSummary (tags: LibraryTags) : string =
            if List.isEmpty tags.Artists
            then String.Empty
            else String.Join(", ", tags.Artists)

        let printFileSummary fileTags =
            let artist = artistSummary fileTags
            let title = fileTags.Title
            let duration = String.formatTimeSpan fileTags.Duration
            let extNoPeriod = (Path.GetExtension fileTags.FileName)[1..] |> _.ToUpperInvariant()
            let bitRate = $"{fileTags.BitRate}kbps"
            let fileSize = String.formatBytes fileTags.FileSize
            printf $"    • {artist}"
            printfGray " — "
            printf $"{title}"
            printfGray $"  <{duration} {extNoPeriod} {bitRate} {fileSize}>{String.nl}"

        let printHeader () =
            tagList
            |> NList.head
            |> mainArtistSummary ", "
            |> printfn "%d. %s" (index + 1) // Start numbering at 1, not 0.

        let printTags () =
            tagList |> NList.iter printFileSummary

        printHeader ()
        printTags ()

    match groupedTracksOpt with
    | Some group -> group |> NList.iteri printGroup
    | None -> printfn "No duplicates found."
