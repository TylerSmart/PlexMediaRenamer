# Plex Media Renamer

This app is a simple utility that can be used to rename media files that will be utilized by Plex. It will use the [API from TMDB](https://developer.themoviedb.org/docs) to look over a set of files and rename it. For TV series, it will have the series name, series start year, episode name, and the season and episode numbering. Movies will have the movie name and release year. If the existing file has any existing tags on it, they will persist. The file type will also persist. The program should be capable of looking through an entire directory recursively. For TV shows, the directory will be flattened, with any clearly unknown files being put into an "Unknown" folder. The program should also be capable of handling slight mistakes in spelling. If the name of a show or movie is ambiguous, the program should confirm with the user. Tags should be seperated by a single space. Characters like ":" should be replaced with a "-" with proper spacing (i.e. "Mission: Impossible III" would become "Mission - Impossible III"), any other illegal characters should be removed.

## Examples

### TV Series

* Sherlock
	* A Study in Pink.mkv -> Sherlock (2010) - S01E01 - A Study in Pink.mkv
	* S1E2.mkv -> Sherlock (2010) - S01E02 - The Blind Banker.mkv
	* S01E03 The Great Game [1080p] [10bit].mp4 -> Sherlock (2010) - S01E03 - The Great Game [1080p] [10bit].mp4

### Movies

* Lord of the Rings Fellowship -> Lord of the Rings The Fellowship of the Ring (2001).mkv
* Avengers Endgame 2019.mp4 -> Avengers Endgame (2019).mp4
* The Matrx [4k][10bit] -> The Matrix (1999) [4k] [10bit].mkv