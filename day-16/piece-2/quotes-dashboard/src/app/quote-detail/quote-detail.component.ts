import { DatePipe } from '@angular/common';
import { Component, computed, effect, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { Title } from '@angular/platform-browser';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { BehaviorSubject, Observable, catchError, combineLatest, map, of, startWith, switchMap } from 'rxjs';

import { Quote, RemoteData } from '../models/quote.model';
import { avatarHue, describeError, initials, parseQuoteId, quoteTransitionName } from '../quotes/quote-view';
import { QuoteService } from '../services/quote.service';

/** /quotes/:id, one quote from GET /api/quotes/{id}. Loaded lazily: see app.routes.ts. */
@Component({
  selector: 'app-quote-detail',
  imports: [DatePipe, RouterLink],
  templateUrl: './quote-detail.component.html',
  // The list's stylesheet has the shared look: hero, panel, detail card, skeleton, states.
  styleUrls: ['../quotes/quotes.component.css', './quote-detail.component.css'],
})
export class QuoteDetailComponent {
  private readonly quoteService = inject(QuoteService);
  private readonly route = inject(ActivatedRoute);
  private readonly title = inject(Title);

  // An observable, not the snapshot: going from /quotes/1 to /quotes/2 reuses this component.
  private readonly id$ = this.route.paramMap.pipe(map((params) => parseQuoteId(params.get('id'))));
  private readonly reload$ = new BehaviorSubject<void>(undefined);

  /** Null when the URL does not contain a usable id. */
  readonly id = toSignal(this.id$, { requireSync: true });

  /** 'idle' only for an invalid id, which is never sent to the API. */
  readonly state = toSignal(
    combineLatest([this.id$, this.reload$]).pipe(
      // switchMap cancels the previous request, so a slow answer can't replace a newer quote.
      switchMap(([id]) => (id === null ? of<RemoteData<Quote>>({ status: 'idle' }) : this.load(id))),
    ),
    { requireSync: true },
  );

  readonly quote = computed(() => {
    const state = this.state();
    return state.status === 'loaded' ? state.data : null;
  });
  readonly failure = computed(() => {
    const state = this.state();
    return state.status === 'error' ? state : null;
  });
  /** On the panel, not the quote: it must exist while the quote is still loading, when the transition starts. */
  readonly transitionName = computed(() => {
    const id = this.id();
    return id === null ? null : quoteTransitionName(id);
  });

  readonly initials = initials;
  readonly avatarHue = avatarHue;

  constructor() {
    effect(() => {
      const quote = this.quote();
      this.title.setTitle(quote ? `#${quote.id} · ${quote.author} — Quotes Dashboard` : 'Quote — Quotes Dashboard');
    });
  }

  retry(): void {
    this.reload$.next();
  }

  private load(id: number): Observable<RemoteData<Quote>> {
    return this.quoteService.getQuote(id).pipe(
      map((data): RemoteData<Quote> => ({ status: 'loaded', data })),
      catchError((error: unknown) =>
        of<RemoteData<Quote>>({ status: 'error', ...describeError(error, `quote #${id}`) }),
      ),
      startWith<RemoteData<Quote>>({ status: 'loading' }),
    );
  }
}
