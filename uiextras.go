package main

import "github.com/tailscale/walk"

// SnowDownloader visual system: neutral surfaces with violet/blue accents.
// Colors are intentionally applied to custom-drawn elements and status text;
// native controls retain Windows rendering for accessibility and consistency.
var (
	colRunning  = walk.RGB(124, 92, 255)
	colDone     = walk.RGB(38, 166, 127)
	colError    = walk.RGB(225, 84, 104)
	colCanceled = walk.RGB(139, 146, 163)

	barTrack   = walk.RGB(224, 228, 238)
	barRunning = walk.RGB(111, 91, 245)
	barDone    = walk.RGB(42, 173, 130)
	barText    = walk.RGB(30, 34, 48)
)

func (a *SnowApp) styleCell(t *JobTable, style *walk.CellStyle) {
	row, col := style.Row(), style.Col()
	if row < 0 || col < 0 {
		return
	}

	t.mu.Lock()
	if row >= len(t.items) {
		t.mu.Unlock()
		return
	}
	j := t.items[row]
	state, pct, text := j.State, j.PctVal, j.Percent
	t.mu.Unlock()

	switch col {
	case 1:
		if t.sel[row] {
			return
		}
		switch state {
		case stRunning:
			style.TextColor = colRunning
		case stDone:
			style.TextColor = colDone
		case stError:
			style.TextColor = colError
		case stCanceled:
			style.TextColor = colCanceled
		}
	case 2:
		a.drawProgress(style, state, pct, text)
	}
}

func (a *SnowApp) drawProgress(style *walk.CellStyle, state jobState, pct float64, text string) {
	if a.cellFont == nil {
		return
	}
	b := style.BoundsPixels()
	if b.Width <= 0 || b.Height <= 0 {
		return
	}
	canvas := style.Canvas()
	if canvas == nil {
		return
	}

	if br, err := walk.NewSolidColorBrush(style.BackgroundColor); err == nil {
		_ = canvas.FillRectanglePixels(br, b)
		br.Dispose()
	}

	textColor := style.TextColor
	hasBar := pct >= 0 && (state == stRunning || state == stDone)
	if state == stDone {
		pct, text = 100, "100%"
	}
	if hasBar {
		padX, padY := 7, b.Height/4
		track := walk.Rectangle{X:b.X+padX,Y:b.Y+padY,Width:b.Width-2*padX,Height:b.Height-2*padY}
		if track.Width > 2 && track.Height > 2 {
			if br, err := walk.NewSolidColorBrush(barTrack); err == nil {
				_ = canvas.FillRectanglePixels(br, track)
				br.Dispose()
			}
			w := int(float64(track.Width)*pct/100)
			if w > track.Width { w=track.Width }
			if w > 0 {
				fillColor := barRunning
				if state == stDone { fillColor=barDone }
				fill := walk.Rectangle{X:track.X,Y:track.Y,Width:w,Height:track.Height}
				if br, err := walk.NewSolidColorBrush(fillColor); err == nil {
					_ = canvas.FillRectanglePixels(br, fill)
					br.Dispose()
				}
			}
			textColor = barText
		}
	}
	if text != "" {
		_ = canvas.DrawTextPixels(text,a.cellFont,textColor,b,walk.TextCenter|walk.TextVCenter|walk.TextSingleLine)
	}
}

func loadAppIcon() *walk.Icon {
	for _, id := range []int{2, 7} {
		if ic, err := walk.NewIconFromResourceId(id); err == nil && ic != nil {
			return ic
		}
	}
	return walk.IconApplication()
}

func (a *SnowApp) notify(title, msg string, isErr bool) {
	a.ui(func() {
		if a.ni == nil { return }
		if isErr { _ = a.ni.ShowError(title,msg) } else { _ = a.ni.ShowInfo(title,msg) }
	})
}
