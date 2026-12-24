import { Routes } from '@angular/router';
import { ComparePageComponent } from './pages/compare-page/compare-page.component';

export const routes: Routes = [
  {
    path: '',
    component: ComparePageComponent,
  },
  {
    path: '**',
    redirectTo: '',
  },
];
